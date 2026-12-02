using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewMeasurements.Models.Queries;
using BrewBotApp.Application.BrewMeasurements.Models.Results;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed class BrewMeasurementRepository : IBrewMeasurementRepository
{
    private readonly IUnitOfWork unitOfWork;

    public BrewMeasurementRepository(IUnitOfWork unitOfWork)
    {
        this.unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
    }

    public async Task<QueryResult<BrewMeasurementPage>> ListMeasurementsAsync(
        Guid ownerId,
        BrewMeasurementListQuery query,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (ownerId == Guid.Empty)
        {
            throw new ArgumentException("Owner ID cannot be empty.", nameof(ownerId));
        }

        ArgumentNullException.ThrowIfNull(query);

        var sessionGate = await this
            .unitOfWork.GetTable<BrewSessionRow>()
            .AsNoTracking()
            .Where(session =>
                session.UserId == ownerId
                && session.Id == query.BrewSessionId
                && (query.IncludeArchived || session.ArchivedAt == null)
            )
            .Select(session => new
            {
                SessionId = session.Id,
                HasBrokenCurrentPointer = this
                    .unitOfWork.GetTable<BrewMeasurementRow>()
                    .Any(measurement =>
                        measurement.UserId == ownerId
                        && measurement.BrewSessionId == session.Id
                        && measurement.CurrentRevisionId != null
                        && (
                            measurement.CurrentRevisionId == Guid.Empty
                            || !this
                                .unitOfWork.GetTable<MeasurementRevisionRow>()
                                .Any(revision =>
                                    revision.UserId == ownerId
                                    && revision.BrewSessionId == session.Id
                                    && revision.MeasurementId == measurement.Id
                                    && revision.Id == measurement.CurrentRevisionId
                                    && revision.RevisionNumber >= 1
                                )
                        )
                    ),
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (sessionGate is null)
        {
            return QueryResult<BrewMeasurementPage>.Failure(
                new QueryError(QueryFailureKind.NotFound)
            );
        }

        if (sessionGate.HasBrokenCurrentPointer)
        {
            return QueryResult<BrewMeasurementPage>.Failure(
                new QueryError(QueryFailureKind.InvalidData, "CurrentRevisionId")
            );
        }

        var scopedHeaders = this
            .unitOfWork.GetTable<BrewMeasurementRow>()
            .AsNoTracking()
            .Where(measurement =>
                measurement.UserId == ownerId
                && measurement.BrewSessionId == query.BrewSessionId
                && measurement.CurrentRevisionId != null
            );

        if (query.Kind is not null)
        {
            scopedHeaders = scopedHeaders.Where(measurement => measurement.Kind == query.Kind);
        }

        var validMeasurements =
            from measurement in scopedHeaders
            join revision in this.unitOfWork.GetTable<MeasurementRevisionRow>().AsNoTracking()
                on new
                {
                    measurement.UserId,
                    measurement.BrewSessionId,
                    MeasurementId = measurement.Id,
                    RevisionId = measurement.CurrentRevisionId,
                } equals new
                {
                    revision.UserId,
                    revision.BrewSessionId,
                    revision.MeasurementId,
                    RevisionId = (Guid?)revision.Id,
                }
            where revision.RevisionNumber >= 1 && !revision.IsVoid
            select new { measurement, revision };

        if (query.Stage is not null)
        {
            validMeasurements = validMeasurements.Where(item => item.revision.Stage == query.Stage);
        }

        if (query.ObservedFrom is not null)
        {
            var observedFrom = query.ObservedFrom.Value;
            validMeasurements = validMeasurements.Where(item =>
                item.revision.ObservedOn >= observedFrom
            );
        }

        if (query.ObservedThrough is not null)
        {
            var observedThrough = query.ObservedThrough.Value;
            validMeasurements = validMeasurements.Where(item =>
                item.revision.ObservedOn <= observedThrough
            );
        }

        var totalRows = await validMeasurements.CountAsync(cancellationToken);
        if (totalRows == 0 || query.Offset >= totalRows)
        {
            return QueryResult<BrewMeasurementPage>.Success(
                new BrewMeasurementPage(query, [], totalRows, false)
            );
        }

        var pageHeaders = await validMeasurements
            .OrderByDescending(item => item.revision.ObservedOn)
            .ThenBy(item => item.revision.ObservedAt == null)
            .ThenByDescending(item => item.revision.ObservedAt)
            .ThenBy(item => item.measurement.Id)
            .Skip(query.Offset)
            .Take(query.Limit)
            .Select(item => new BrewMeasurementListHeaderContext
            {
                MeasurementId = item.measurement.Id,
                OwnerId = item.measurement.UserId,
                BrewSessionId = item.measurement.BrewSessionId,
                Kind = item.measurement.Kind,
                CurrentRevisionId = item.revision.Id,
                CreatedAt = item.measurement.CreatedAt,
                UpdatedAt = item.measurement.UpdatedAt,
                CurrentRevision = new BrewMeasurementRevisionContext
                {
                    Id = item.revision.Id,
                    OwnerId = item.revision.UserId,
                    BrewSessionId = item.revision.BrewSessionId,
                    MeasurementId = item.revision.MeasurementId,
                    RevisionNumber = item.revision.RevisionNumber,
                    RawValue = item.revision.RawValue,
                    RawUnit = item.revision.RawUnit,
                    Stage = item.revision.Stage,
                    StepId = item.revision.StepId,
                    Method = item.revision.Method,
                    DeviceId = item.revision.DeviceId,
                    DeviceNameSnapshot = item.revision.DeviceNameSnapshot,
                    TemperatureC = item.revision.TemperatureC,
                    ObservedOn = item.revision.ObservedOn,
                    ObservedAt = item.revision.ObservedAt,
                    ObservedTimeZone = item.revision.ObservedTimeZone,
                    TimePrecision = item.revision.TimePrecision,
                    FermentationContext = item.revision.FermentationContext,
                    InstrumentOffset = item.revision.InstrumentOffset,
                    InstrumentOffsetUnit = item.revision.InstrumentOffsetUnit,
                    CalibrationTemperatureC = item.revision.CalibrationTemperatureC,
                    WortCorrectionFactor = item.revision.WortCorrectionFactor,
                    IsVoid = item.revision.IsVoid,
                    Notes = item.revision.Notes,
                    CreatedAt = item.revision.CreatedAt,
                },
            })
            .ToListAsync(cancellationToken);

        if (pageHeaders.Count == 0)
        {
            return BrewMeasurementProjection.BuildPage(
                ownerId,
                query,
                totalRows,
                pageHeaders,
                [],
                []
            );
        }

        var pageRevisionIds = pageHeaders
            .Select(item => item.CurrentRevisionId)
            .Distinct()
            .ToList();
        var pageMeasurementIds = pageHeaders.Select(item => item.MeasurementId).Distinct().ToList();

        var corrections = await this.LoadCorrectionsAsync(
            ownerId,
            query.BrewSessionId,
            pageRevisionIds,
            cancellationToken
        );
        var selections = await this.LoadSelectionsAsync(
            ownerId,
            query.BrewSessionId,
            pageMeasurementIds,
            cancellationToken
        );

        return BrewMeasurementProjection.BuildPage(
            ownerId,
            query,
            totalRows,
            pageHeaders,
            corrections,
            selections
        );
    }

    public async Task<QueryResult<BrewMeasurementDetails>> GetMeasurementAsync(
        Guid ownerId,
        BrewMeasurementDetailsQuery query,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (ownerId == Guid.Empty)
        {
            throw new ArgumentException("Owner ID cannot be empty.", nameof(ownerId));
        }

        ArgumentNullException.ThrowIfNull(query);

        var root = await this
            .unitOfWork.GetTable<BrewMeasurementRow>()
            .AsNoTracking()
            .Where(measurement =>
                measurement.UserId == ownerId
                && measurement.BrewSessionId == query.BrewSessionId
                && measurement.Id == query.MeasurementId
                && this.unitOfWork.GetTable<BrewSessionRow>()
                    .Any(session =>
                        session.UserId == ownerId
                        && session.Id == query.BrewSessionId
                        && (query.IncludeArchived || session.ArchivedAt == null)
                    )
            )
            .Select(measurement => new BrewMeasurementDetailRootContext
            {
                MeasurementId = measurement.Id,
                OwnerId = measurement.UserId,
                BrewSessionId = measurement.BrewSessionId,
                Kind = measurement.Kind,
                CurrentRevisionId = measurement.CurrentRevisionId,
                CreatedAt = measurement.CreatedAt,
                UpdatedAt = measurement.UpdatedAt,
                CurrentRevision =
                    measurement.CurrentRevisionId == null
                        ? null
                        : this
                            .unitOfWork.GetTable<MeasurementRevisionRow>()
                            .Where(revision =>
                                revision.UserId == ownerId
                                && revision.BrewSessionId == query.BrewSessionId
                                && revision.MeasurementId == measurement.Id
                                && revision.Id == measurement.CurrentRevisionId
                            )
                            .Select(revision => new BrewMeasurementRevisionContext
                            {
                                Id = revision.Id,
                                OwnerId = revision.UserId,
                                BrewSessionId = revision.BrewSessionId,
                                MeasurementId = revision.MeasurementId,
                                RevisionNumber = revision.RevisionNumber,
                                RawValue = revision.RawValue,
                                RawUnit = revision.RawUnit,
                                Stage = revision.Stage,
                                StepId = revision.StepId,
                                Method = revision.Method,
                                DeviceId = revision.DeviceId,
                                DeviceNameSnapshot = revision.DeviceNameSnapshot,
                                TemperatureC = revision.TemperatureC,
                                ObservedOn = revision.ObservedOn,
                                ObservedAt = revision.ObservedAt,
                                ObservedTimeZone = revision.ObservedTimeZone,
                                TimePrecision = revision.TimePrecision,
                                FermentationContext = revision.FermentationContext,
                                InstrumentOffset = revision.InstrumentOffset,
                                InstrumentOffsetUnit = revision.InstrumentOffsetUnit,
                                CalibrationTemperatureC = revision.CalibrationTemperatureC,
                                WortCorrectionFactor = revision.WortCorrectionFactor,
                                IsVoid = revision.IsVoid,
                                Notes = revision.Notes,
                                CreatedAt = revision.CreatedAt,
                            })
                            .FirstOrDefault(),
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (root is null)
        {
            return QueryResult<BrewMeasurementDetails>.Failure(
                new QueryError(QueryFailureKind.NotFound)
            );
        }

        var rootFailure = BrewMeasurementProjection.ValidateDetailRoot(ownerId, query, root);
        if (rootFailure is not null)
        {
            return rootFailure;
        }

        var revisions = await this
            .unitOfWork.GetTable<MeasurementRevisionRow>()
            .AsNoTracking()
            .Where(revision =>
                revision.UserId == ownerId
                && revision.BrewSessionId == query.BrewSessionId
                && revision.MeasurementId == query.MeasurementId
            )
            .OrderBy(revision => revision.RevisionNumber)
            .ThenBy(revision => revision.Id)
            .Select(revision => new BrewMeasurementRevisionContext
            {
                Id = revision.Id,
                OwnerId = revision.UserId,
                BrewSessionId = revision.BrewSessionId,
                MeasurementId = revision.MeasurementId,
                RevisionNumber = revision.RevisionNumber,
                RawValue = revision.RawValue,
                RawUnit = revision.RawUnit,
                Stage = revision.Stage,
                StepId = revision.StepId,
                Method = revision.Method,
                DeviceId = revision.DeviceId,
                DeviceNameSnapshot = revision.DeviceNameSnapshot,
                TemperatureC = revision.TemperatureC,
                ObservedOn = revision.ObservedOn,
                ObservedAt = revision.ObservedAt,
                ObservedTimeZone = revision.ObservedTimeZone,
                TimePrecision = revision.TimePrecision,
                FermentationContext = revision.FermentationContext,
                InstrumentOffset = revision.InstrumentOffset,
                InstrumentOffsetUnit = revision.InstrumentOffsetUnit,
                CalibrationTemperatureC = revision.CalibrationTemperatureC,
                WortCorrectionFactor = revision.WortCorrectionFactor,
                IsVoid = revision.IsVoid,
                Notes = revision.Notes,
                CreatedAt = revision.CreatedAt,
            })
            .ToListAsync(cancellationToken);

        var revisionIds = revisions.Select(revision => revision.Id).Distinct().ToList();
        var corrections =
            revisionIds.Count == 0
                ? []
                : await this.LoadCorrectionsAsync(
                    ownerId,
                    query.BrewSessionId,
                    revisionIds,
                    cancellationToken
                );

        var selections = await this.LoadSelectionsAsync(
            ownerId,
            query.BrewSessionId,
            [query.MeasurementId],
            cancellationToken
        );

        return BrewMeasurementProjection.BuildDetails(
            ownerId,
            query,
            root,
            revisions,
            corrections,
            selections
        );
    }

    private Task<List<BrewMeasurementCorrectionContext>> LoadCorrectionsAsync(
        Guid ownerId,
        Guid brewSessionId,
        IReadOnlyCollection<Guid> revisionIds,
        CancellationToken cancellationToken
    ) =>
        this
            .unitOfWork.GetTable<MeasurementCorrectionRow>()
            .AsNoTracking()
            .Where(correction =>
                correction.UserId == ownerId
                && correction.BrewSessionId == brewSessionId
                && revisionIds.Contains(correction.MeasurementRevisionId)
            )
            .Select(correction => new BrewMeasurementCorrectionContext
            {
                CorrectionId = correction.Id,
                OwnerId = correction.UserId,
                BrewSessionId = correction.BrewSessionId,
                MeasurementRevisionId = correction.MeasurementRevisionId,
                FormulaKey = correction.FormulaKey,
                FormulaVersion = correction.FormulaVersion,
                State = correction.State,
                CorrectedValue = correction.CorrectedValue,
                CorrectedUnit = correction.CorrectedUnit,
                OriginalExtractRevisionId = correction.OriginalExtractRevisionId,
                OriginalExtractBrix = correction.OriginalExtractBrix,
                UnavailableReason = correction.UnavailableReason,
                CreatedAt = correction.CreatedAt,
            })
            .ToListAsync(cancellationToken);

    private Task<List<BrewMeasurementSelectionContext>> LoadSelectionsAsync(
        Guid ownerId,
        Guid brewSessionId,
        IReadOnlyCollection<Guid> measurementIds,
        CancellationToken cancellationToken
    ) =>
        this
            .unitOfWork.GetTable<BrewMeasurementSelectionRow>()
            .AsNoTracking()
            .Where(selection =>
                selection.UserId == ownerId
                && selection.BrewSessionId == brewSessionId
                && measurementIds.Contains(selection.MeasurementId)
            )
            .Select(selection => new BrewMeasurementSelectionContext
            {
                SelectionId = selection.Id,
                OwnerId = selection.UserId,
                BrewSessionId = selection.BrewSessionId,
                MeasurementId = selection.MeasurementId,
                Role = selection.Role,
                CreatedAt = selection.CreatedAt,
                UpdatedAt = selection.UpdatedAt,
            })
            .ToListAsync(cancellationToken);
}
