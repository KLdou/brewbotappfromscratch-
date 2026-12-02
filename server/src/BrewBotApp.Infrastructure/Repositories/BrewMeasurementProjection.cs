using BrewBotApp.Application.BrewMeasurements.Models.Queries;
using BrewBotApp.Application.BrewMeasurements.Models.Results;
using BrewBotApp.Application.Common.Queries;

namespace BrewBotApp.Infrastructure.Repositories;

/// <summary>
/// Pure projection validation and in-memory assembly seam for BrewMeasurement list and detail reads.
/// </summary>
public static class BrewMeasurementProjection
{
    public static QueryResult<BrewMeasurementPage> BuildPage(
        Guid expectedOwnerId,
        BrewMeasurementListQuery query,
        int totalRows,
        IReadOnlyList<BrewMeasurementListHeaderContext> headers,
        IReadOnlyList<BrewMeasurementCorrectionContext> corrections,
        IReadOnlyList<BrewMeasurementSelectionContext> selections
    )
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(headers);
        ArgumentNullException.ThrowIfNull(corrections);
        ArgumentNullException.ThrowIfNull(selections);

        if (expectedOwnerId == Guid.Empty || query.BrewSessionId == Guid.Empty)
        {
            return QueryResult<BrewMeasurementPage>.Failure(
                new QueryError(QueryFailureKind.InvalidData, "BrewSessionId")
            );
        }

        if (totalRows < 0)
        {
            return QueryResult<BrewMeasurementPage>.Failure(
                new QueryError(QueryFailureKind.InvalidData, "TotalRows")
            );
        }

        var correctionsByRevision = GroupCorrectionsByRevision(
            expectedOwnerId,
            query.BrewSessionId,
            corrections,
            out var correctionError
        );
        if (correctionError is not null)
        {
            return QueryResult<BrewMeasurementPage>.Failure(correctionError);
        }

        var selectionsByMeasurement = GroupSelectionsByMeasurement(
            expectedOwnerId,
            query.BrewSessionId,
            selections,
            out var selectionError
        );
        if (selectionError is not null)
        {
            return QueryResult<BrewMeasurementPage>.Failure(selectionError);
        }

        var items = new List<BrewMeasurementSummary>(headers.Count);
        foreach (var header in headers)
        {
            if (
                header.MeasurementId == Guid.Empty
                || header.OwnerId != expectedOwnerId
                || header.BrewSessionId != query.BrewSessionId
            )
            {
                return QueryResult<BrewMeasurementPage>.Failure(
                    new QueryError(QueryFailureKind.InvalidData, "MeasurementId")
                );
            }

            if (
                !IsValidCurrentRevision(
                    expectedOwnerId,
                    query.BrewSessionId,
                    header.MeasurementId,
                    header.CurrentRevisionId,
                    header.CurrentRevision
                )
            )
            {
                return QueryResult<BrewMeasurementPage>.Failure(
                    new QueryError(QueryFailureKind.InvalidData, "CurrentRevisionId")
                );
            }

            var revisionCorrections = correctionsByRevision!.GetValueOrDefault(
                header.CurrentRevisionId,
                []
            );
            var mappedRevision = MapRevision(header.CurrentRevision, revisionCorrections);
            var selectedRoles = selectionsByMeasurement!.TryGetValue(
                header.MeasurementId,
                out var measurementSelections
            )
                ? measurementSelections
                    .Select(selection => selection.Role)
                    .Distinct(StringComparer.Ordinal)
                    .ToArray()
                : Array.Empty<string>();

            items.Add(
                new BrewMeasurementSummary(
                    header.MeasurementId,
                    header.BrewSessionId,
                    header.Kind,
                    header.CurrentRevisionId,
                    header.CreatedAt,
                    header.UpdatedAt,
                    mappedRevision,
                    selectedRoles
                )
            );
        }

        var hasMore = (long)query.Offset + items.Count < totalRows;
        return QueryResult<BrewMeasurementPage>.Success(
            new BrewMeasurementPage(query, items, totalRows, hasMore)
        );
    }

    public static QueryResult<BrewMeasurementDetails>? ValidateDetailRoot(
        Guid expectedOwnerId,
        BrewMeasurementDetailsQuery query,
        BrewMeasurementDetailRootContext root
    )
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(root);

        if (
            expectedOwnerId == Guid.Empty
            || query.BrewSessionId == Guid.Empty
            || query.MeasurementId == Guid.Empty
            || root.OwnerId != expectedOwnerId
            || root.BrewSessionId != query.BrewSessionId
            || root.MeasurementId == Guid.Empty
            || root.MeasurementId != query.MeasurementId
        )
        {
            return QueryResult<BrewMeasurementDetails>.Failure(
                new QueryError(QueryFailureKind.InvalidData, "MeasurementId")
            );
        }

        if (root.CurrentRevisionId is null)
        {
            if (root.CurrentRevision is not null)
            {
                return QueryResult<BrewMeasurementDetails>.Failure(
                    new QueryError(QueryFailureKind.InvalidData, "CurrentRevisionId")
                );
            }

            return QueryResult<BrewMeasurementDetails>.Failure(
                new QueryError(QueryFailureKind.NotFound)
            );
        }

        if (
            !IsValidCurrentRevision(
                expectedOwnerId,
                query.BrewSessionId,
                root.MeasurementId,
                root.CurrentRevisionId.Value,
                root.CurrentRevision
            )
        )
        {
            return QueryResult<BrewMeasurementDetails>.Failure(
                new QueryError(QueryFailureKind.InvalidData, "CurrentRevisionId")
            );
        }

        if (root.CurrentRevision!.IsVoid)
        {
            return QueryResult<BrewMeasurementDetails>.Failure(
                new QueryError(QueryFailureKind.NotFound)
            );
        }

        return null;
    }

    public static QueryResult<BrewMeasurementDetails> BuildDetails(
        Guid expectedOwnerId,
        BrewMeasurementDetailsQuery query,
        BrewMeasurementDetailRootContext root,
        IReadOnlyList<BrewMeasurementRevisionContext> revisions,
        IReadOnlyList<BrewMeasurementCorrectionContext> corrections,
        IReadOnlyList<BrewMeasurementSelectionContext> selections
    )
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(revisions);
        ArgumentNullException.ThrowIfNull(corrections);
        ArgumentNullException.ThrowIfNull(selections);

        var rootFailure = ValidateDetailRoot(expectedOwnerId, query, root);
        if (rootFailure is not null)
        {
            return rootFailure;
        }

        var correctionsByRevision = GroupCorrectionsByRevision(
            expectedOwnerId,
            query.BrewSessionId,
            corrections,
            out var correctionError
        );
        if (correctionError is not null)
        {
            return QueryResult<BrewMeasurementDetails>.Failure(correctionError);
        }

        var selectionsByMeasurement = GroupSelectionsByMeasurement(
            expectedOwnerId,
            query.BrewSessionId,
            selections,
            out var selectionError
        );
        if (selectionError is not null)
        {
            return QueryResult<BrewMeasurementDetails>.Failure(selectionError);
        }

        var seenIds = new HashSet<Guid>();
        var seenNumbers = new HashSet<int>();
        var assembledRevisions = new List<BrewMeasurementRevision>(revisions.Count);
        BrewMeasurementRevision? currentRevision = null;
        var expectedCurrentRevisionId = root.CurrentRevisionId!.Value;

        foreach (var revision in revisions)
        {
            if (
                revision.Id == Guid.Empty
                || revision.OwnerId != expectedOwnerId
                || revision.BrewSessionId != query.BrewSessionId
                || revision.MeasurementId != root.MeasurementId
                || revision.RevisionNumber < 1
                || !seenIds.Add(revision.Id)
                || !seenNumbers.Add(revision.RevisionNumber)
            )
            {
                return QueryResult<BrewMeasurementDetails>.Failure(
                    new QueryError(QueryFailureKind.InvalidData, "Revisions")
                );
            }

            var mapped = MapRevision(
                revision,
                correctionsByRevision!.GetValueOrDefault(revision.Id, [])
            );
            assembledRevisions.Add(mapped);

            if (revision.Id == expectedCurrentRevisionId)
            {
                currentRevision = mapped;
            }
        }

        if (currentRevision is null)
        {
            return QueryResult<BrewMeasurementDetails>.Failure(
                new QueryError(QueryFailureKind.InvalidData, "Revisions")
            );
        }

        var orderedRevisions = assembledRevisions
            .OrderBy(revision => revision.RevisionNumber)
            .ThenBy(revision => revision.RevisionId)
            .ToArray();

        var orderedSelections = selectionsByMeasurement!.TryGetValue(
            root.MeasurementId,
            out var measurementSelections
        )
            ? measurementSelections
            : Array.Empty<BrewMeasurementSelection>();

        return QueryResult<BrewMeasurementDetails>.Success(
            new BrewMeasurementDetails(
                root.MeasurementId,
                root.BrewSessionId,
                root.Kind,
                expectedCurrentRevisionId,
                root.CreatedAt,
                root.UpdatedAt,
                currentRevision,
                orderedRevisions,
                orderedSelections
            )
        );
    }

    private static bool IsValidCurrentRevision(
        Guid expectedOwnerId,
        Guid expectedSessionId,
        Guid expectedMeasurementId,
        Guid currentRevisionId,
        BrewMeasurementRevisionContext? revision
    ) =>
        currentRevisionId != Guid.Empty
        && revision is not null
        && revision.Id == currentRevisionId
        && revision.OwnerId == expectedOwnerId
        && revision.BrewSessionId == expectedSessionId
        && revision.MeasurementId == expectedMeasurementId
        && revision.RevisionNumber >= 1;

    private static Dictionary<
        Guid,
        IReadOnlyList<BrewMeasurementCorrection>
    >? GroupCorrectionsByRevision(
        Guid expectedOwnerId,
        Guid expectedSessionId,
        IReadOnlyList<BrewMeasurementCorrectionContext> corrections,
        out QueryError? error
    )
    {
        foreach (var correction in corrections)
        {
            if (
                correction.CorrectionId == Guid.Empty
                || correction.OwnerId != expectedOwnerId
                || correction.BrewSessionId != expectedSessionId
                || correction.MeasurementRevisionId == Guid.Empty
            )
            {
                error = new QueryError(QueryFailureKind.InvalidData, "Corrections");
                return null;
            }
        }

        error = null;
        return corrections
            .GroupBy(correction => correction.MeasurementRevisionId)
            .ToDictionary(
                group => group.Key,
                group =>
                    (IReadOnlyList<BrewMeasurementCorrection>)
                        group
                            .OrderBy(correction => correction.CreatedAt)
                            .ThenBy(correction => correction.FormulaKey, StringComparer.Ordinal)
                            .ThenBy(correction => correction.FormulaVersion, StringComparer.Ordinal)
                            .ThenBy(correction => correction.CorrectionId)
                            .Select(MapCorrection)
                            .ToArray()
            );
    }

    private static Dictionary<
        Guid,
        IReadOnlyList<BrewMeasurementSelection>
    >? GroupSelectionsByMeasurement(
        Guid expectedOwnerId,
        Guid expectedSessionId,
        IReadOnlyList<BrewMeasurementSelectionContext> selections,
        out QueryError? error
    )
    {
        foreach (var selection in selections)
        {
            if (
                selection.SelectionId == Guid.Empty
                || selection.OwnerId != expectedOwnerId
                || selection.BrewSessionId != expectedSessionId
                || selection.MeasurementId == Guid.Empty
                || string.IsNullOrWhiteSpace(selection.Role)
            )
            {
                error = new QueryError(QueryFailureKind.InvalidData, "SelectedRoles");
                return null;
            }
        }

        error = null;
        return selections
            .GroupBy(selection => selection.MeasurementId)
            .ToDictionary(
                group => group.Key,
                group =>
                    (IReadOnlyList<BrewMeasurementSelection>)
                        group
                            .OrderBy(selection => selection.Role, StringComparer.Ordinal)
                            .ThenBy(selection => selection.SelectionId)
                            .Select(selection => new BrewMeasurementSelection(
                                selection.SelectionId,
                                selection.Role,
                                selection.CreatedAt,
                                selection.UpdatedAt
                            ))
                            .ToArray()
            );
    }

    private static BrewMeasurementCorrection MapCorrection(BrewMeasurementCorrectionContext row) =>
        new(
            row.CorrectionId,
            row.MeasurementRevisionId,
            row.FormulaKey,
            row.FormulaVersion,
            row.State,
            row.CorrectedValue,
            row.CorrectedUnit,
            row.OriginalExtractRevisionId,
            row.OriginalExtractBrix,
            row.UnavailableReason,
            row.CreatedAt
        );

    private static BrewMeasurementRevision MapRevision(
        BrewMeasurementRevisionContext row,
        IReadOnlyList<BrewMeasurementCorrection> corrections
    ) =>
        new(
            row.Id,
            row.RevisionNumber,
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
            row.CreatedAt,
            corrections
        );
}

public sealed record BrewMeasurementListHeaderContext
{
    public Guid MeasurementId { get; init; }
    public Guid OwnerId { get; init; }
    public Guid BrewSessionId { get; init; }
    public string Kind { get; init; } = null!;
    public Guid CurrentRevisionId { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset UpdatedAt { get; init; }
    public BrewMeasurementRevisionContext CurrentRevision { get; init; } = null!;
}

public sealed record BrewMeasurementDetailRootContext
{
    public Guid MeasurementId { get; init; }
    public Guid OwnerId { get; init; }
    public Guid BrewSessionId { get; init; }
    public string Kind { get; init; } = null!;
    public Guid? CurrentRevisionId { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset UpdatedAt { get; init; }
    public BrewMeasurementRevisionContext? CurrentRevision { get; init; }
}

public sealed record BrewMeasurementRevisionContext
{
    public Guid Id { get; init; }
    public Guid OwnerId { get; init; }
    public Guid BrewSessionId { get; init; }
    public Guid MeasurementId { get; init; }
    public int RevisionNumber { get; init; }
    public decimal RawValue { get; init; }
    public string RawUnit { get; init; } = null!;
    public string Stage { get; init; } = null!;
    public Guid? StepId { get; init; }
    public string Method { get; init; } = null!;
    public Guid? DeviceId { get; init; }
    public string? DeviceNameSnapshot { get; init; }
    public decimal? TemperatureC { get; init; }
    public DateOnly ObservedOn { get; init; }
    public DateTimeOffset? ObservedAt { get; init; }
    public string ObservedTimeZone { get; init; } = null!;
    public string TimePrecision { get; init; } = null!;
    public string FermentationContext { get; init; } = null!;
    public decimal? InstrumentOffset { get; init; }
    public string? InstrumentOffsetUnit { get; init; }
    public decimal? CalibrationTemperatureC { get; init; }
    public decimal? WortCorrectionFactor { get; init; }
    public bool IsVoid { get; init; }
    public string? Notes { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
}

public sealed record BrewMeasurementCorrectionContext
{
    public Guid CorrectionId { get; init; }
    public Guid OwnerId { get; init; }
    public Guid BrewSessionId { get; init; }
    public Guid MeasurementRevisionId { get; init; }
    public string FormulaKey { get; init; } = null!;
    public string FormulaVersion { get; init; } = null!;
    public string State { get; init; } = null!;
    public decimal? CorrectedValue { get; init; }
    public string? CorrectedUnit { get; init; }
    public Guid? OriginalExtractRevisionId { get; init; }
    public decimal? OriginalExtractBrix { get; init; }
    public string? UnavailableReason { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
}

public sealed record BrewMeasurementSelectionContext
{
    public Guid SelectionId { get; init; }
    public Guid OwnerId { get; init; }
    public Guid BrewSessionId { get; init; }
    public Guid MeasurementId { get; init; }
    public string Role { get; init; } = null!;
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset UpdatedAt { get; init; }
}
