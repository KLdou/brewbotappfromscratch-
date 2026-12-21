using System.Globalization;
using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewMeasurements.Models.Commands;
using BrewBotApp.Application.BrewMeasurements.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed partial class BrewMeasurementWriteRepository
{
    public async Task<CommandResult<BrewMeasurementCorrectionResult>> CorrectAsync(
        Guid ownerId,
        PreparedCorrectBrewMeasurement command,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidateOwner(ownerId);
        ArgumentNullException.ThrowIfNull(command);

        await using var transaction = await this.BeginCleanMeasurementTransactionAsync(
            cancellationToken
        );

        var (replayResult, beginError) = await this.TryBeginCorrectIdempotentOperationAsync(
            ownerId,
            command,
            transaction,
            cancellationToken
        );
        if (beginError is not null)
        {
            return CommandResult<BrewMeasurementCorrectionResult>.Failure(beginError);
        }

        if (replayResult is not null)
        {
            return replayResult;
        }

        var (session, sessionError) = await this.LoadOwnedSessionForMeasurementMutationAsync(
            ownerId,
            command.Command.BrewSessionId,
            command.Command.ExpectedSessionConcurrencyVersion,
            cancellationToken
        );
        if (sessionError is not null)
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return CommandResult<BrewMeasurementCorrectionResult>.Failure(sessionError);
        }

        var (target, targetError) = await this.LoadOwnedTargetProjectionAsync(
            ownerId,
            session!.Id,
            command.Command.MeasurementId,
            command.Command.ExpectedCurrentRevisionId,
            cancellationToken
        );
        if (targetError is not null)
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return CommandResult<BrewMeasurementCorrectionResult>.Failure(targetError);
        }

        BrewMeasurementCorrectionInput? selectedOgInput = null;
        if (IsDependentFgRefractometer(target!.Kind, target.Method, target.FermentationContext))
        {
            var ogSelection = await this
                .unitOfWork.GetTable<BrewMeasurementSelectionRow>()
                .AsNoTracking()
                .Where(s => s.UserId == ownerId && s.BrewSessionId == session.Id && s.Role == "OG")
                .Select(s => new { s.MeasurementId })
                .SingleOrDefaultAsync(cancellationToken);

            if (ogSelection is not null)
            {
                var (ogMap, ogErr) = await this.LoadValidatedSelectedProjectionsAsync(
                    ownerId,
                    session.Id,
                    [("OG", ogSelection.MeasurementId)],
                    cancellationToken
                );
                if (ogErr is not null)
                {
                    await transaction.RollbackCleanAsync(cancellationToken);
                    return CommandResult<BrewMeasurementCorrectionResult>.Failure(ogErr);
                }

                selectedOgInput = BuildCorrectionInput(ogMap!["OG"]);
            }
        }

        var now = NormalizeUtcToMicroseconds(this.timeProvider.GetUtcNow());
        var targetInput = BuildCorrectionInput(target);
        var outcome = this.correctionService.ComputeCorrection(targetInput, selectedOgInput);

        var selectedRoles = await BuildSelectedRolesForMeasurementQueryable(
                this.unitOfWork.GetTable<BrewMeasurementSelectionRow>(),
                ownerId,
                session.Id,
                target.MeasurementId
            )
            .ToListAsync(cancellationToken);

        var shouldRecalculate = false;
        if (selectedRoles.Count > 0)
        {
            shouldRecalculate = await this.ShouldRecalculateAfterCorrectionAsync(
                ownerId,
                session,
                target.RevisionId,
                selectedRoles,
                outcome,
                cancellationToken
            );
        }

        var (correctionRow, correctionDto) = CreateCorrectionRow(ownerId, session.Id, outcome, now);

        var operationId = Guid.NewGuid();
        var eventId = Guid.NewGuid();
        var auditId = Guid.NewGuid();
        var nextSessionVersion = session.ConcurrencyVersion + 1;

        var operation = InventoryOperationPersistence.CreateOperationRow(
            operationId,
            ownerId,
            correctOperationKind,
            command.Command.IdempotencyKey,
            command.RequestHash,
            now
        );
        operation.TargetSessionId = session.Id;

        var brewEvent = new BrewEventRow
        {
            Id = eventId,
            UserId = ownerId,
            BrewSessionId = session.Id,
            OperationId = operationId,
            Kind = correctedEventKind,
            OccurredAt = target.ObservedAt,
            Description = FormatCorrectionEventDescription(target.Kind, outcome),
            StepId = target.StepId,
            MeasurementId = target.MeasurementId,
            CreatedAt = now,
        };

        var result = new BrewMeasurementCorrectionResult(
            session.Id,
            nextSessionVersion,
            target.MeasurementId,
            target.RevisionId,
            Committed: true,
            WasReplayed: false,
            OperationId: operationId,
            CommittedAt: now,
            Corrections: [correctionDto]
        );

        var audit = new DomainAuditRow
        {
            Id = auditId,
            UserId = ownerId,
            OperationId = operationId,
            EntityKind = auditEntityKind,
            EntityId = target.MeasurementId,
            Action = correctOperationKind,
            Details = BrewMeasurementSelectionAuditSnapshots.CreateCorrectionAudit(
                result,
                createdCorrectionCount: 1
            ),
            CreatedAt = now,
        };
        var correctionAuditLinks = BrewMeasurementCorrectionAuditLinks.CreateLinkRows(
            ownerId,
            operationId,
            now,
            [correctionRow]
        );

        session.UpdatedAt = now;
        this.AdvanceSessionVersionOnce(session, nextSessionVersion);

        this.unitOfWork.Add(operation);
        this.unitOfWork.Add(correctionRow);
        this.unitOfWork.Add(brewEvent);
        this.unitOfWork.Add(audit);
        foreach (var link in correctionAuditLinks)
        {
            this.unitOfWork.Add(link);
        }

        IReadOnlyDictionary<Guid, Guid>? createdByRevId = shouldRecalculate
            ? new Dictionary<Guid, Guid> { [target.RevisionId] = correctionRow.Id }
            : null;

        var commitError = await this.CommitMeasurementMutationAsync(
            transaction,
            session,
            ownerId,
            nextSessionVersion,
            now,
            shouldRecalculate,
            createdByRevId,
            audit,
            cancellationToken
        );
        if (commitError is not null)
        {
            return CommandResult<BrewMeasurementCorrectionResult>.Failure(commitError);
        }

        return CommandResult<BrewMeasurementCorrectionResult>.Success(result);
    }

    private async Task<bool> ShouldRecalculateAfterCorrectionAsync(
        Guid ownerId,
        BrewSessionRow session,
        Guid targetRevisionId,
        IReadOnlyCollection<string> selectedRoles,
        BrewMeasurementCorrectionOutcome outcome,
        CancellationToken cancellationToken
    )
    {
        if (!session.CurrentCalculationId.HasValue)
        {
            return true;
        }

        var currentScope = await BuildCalculationScopeQueryable(
                this.unitOfWork.GetTable<BrewCalculationRow>(),
                ownerId,
                session.Id,
                session.CurrentCalculationId.Value
            )
            .SingleOrDefaultAsync(cancellationToken);

        if (!string.Equals(currentScope, "ActualResult", StringComparison.Ordinal))
        {
            return true;
        }

        var linkedInputs = await BuildCalculationInputCorrectionsQueryable(
                this.unitOfWork.GetTable<CalculationMeasurementInputRow>(),
                this.unitOfWork.GetTable<MeasurementCorrectionRow>(),
                ownerId,
                session.Id,
                session.CurrentCalculationId.Value,
                targetRevisionId,
                selectedRoles
            )
            .ToListAsync(cancellationToken);

        return !HasExactMatchingCorrectionForAllRoles(selectedRoles, linkedInputs, outcome);
    }

    private static bool HasExactMatchingCorrectionForAllRoles(
        IReadOnlyCollection<string> selectedRoles,
        IReadOnlyCollection<CalculationInputCorrectionContentProjection> linkedInputs,
        BrewMeasurementCorrectionOutcome outcome
    )
    {
        var byRole = new Dictionary<string, CalculationInputCorrectionContentProjection>(
            StringComparer.Ordinal
        );
        foreach (var input in linkedInputs)
        {
            if (
                input.Role is null
                || !input.MatchedCorrectionId.HasValue
                || !byRole.TryAdd(input.Role, input)
            )
            {
                return false;
            }
        }

        foreach (var role in selectedRoles)
        {
            if (
                !byRole.TryGetValue(role, out var row)
                || !string.Equals(row.FormulaKey, outcome.FormulaKey, StringComparison.Ordinal)
                || !string.Equals(
                    row.FormulaVersion,
                    outcome.FormulaVersion,
                    StringComparison.Ordinal
                )
                || !string.Equals(row.State, outcome.State, StringComparison.Ordinal)
                || row.CorrectedValue != outcome.CorrectedValue
                || !string.Equals(
                    row.CorrectedUnit,
                    outcome.CorrectedUnit,
                    StringComparison.Ordinal
                )
                || row.OriginalExtractRevisionId != outcome.OriginalExtractRevisionId
                || row.OriginalExtractBrix != outcome.OriginalExtractBrix
                || !string.Equals(
                    row.UnavailableReason,
                    outcome.UnavailableReason,
                    StringComparison.Ordinal
                )
            )
            {
                return false;
            }
        }

        return true;
    }

    private static BrewMeasurementCorrectionInput BuildCorrectionInput(
        OwnedMeasurementCurrentRevisionProjection projection
    ) =>
        new(
            projection.RevisionId,
            projection.Kind,
            projection.RawValue,
            projection.RawUnit,
            projection.Method,
            projection.Stage,
            projection.FermentationContext,
            projection.TemperatureC,
            projection.InstrumentOffset,
            projection.InstrumentOffsetUnit,
            projection.CalibrationTemperatureC,
            projection.WortCorrectionFactor
        );

    private static BrewMeasurementCorrectionInput BuildCorrectionInput(
        string kind,
        MeasurementRevisionRow rev
    ) =>
        new(
            rev.Id,
            kind,
            rev.RawValue,
            rev.RawUnit,
            rev.Method,
            rev.Stage,
            rev.FermentationContext,
            rev.TemperatureC,
            rev.InstrumentOffset,
            rev.InstrumentOffsetUnit,
            rev.CalibrationTemperatureC,
            rev.WortCorrectionFactor
        );

    private static bool IsDependentFgRefractometer(
        string kind,
        string method,
        string fermentationContext
    ) =>
        string.Equals(kind, "Density", StringComparison.Ordinal)
        && string.Equals(method, "Refractometer", StringComparison.Ordinal)
        && string.Equals(fermentationContext, "AlcoholPresent", StringComparison.Ordinal);

    private static (
        MeasurementCorrectionRow Row,
        BrewMeasurementCorrection Dto
    ) CreateCorrectionRow(
        Guid ownerId,
        Guid sessionId,
        BrewMeasurementCorrectionOutcome outcome,
        DateTimeOffset createdAt
    )
    {
        var id = Guid.NewGuid();
        var row = new MeasurementCorrectionRow
        {
            Id = id,
            UserId = ownerId,
            MeasurementRevisionId = outcome.MeasurementRevisionId,
            BrewSessionId = sessionId,
            OriginalExtractRevisionId = outcome.OriginalExtractRevisionId,
            FormulaKey = outcome.FormulaKey,
            FormulaVersion = outcome.FormulaVersion,
            CorrectedValue = outcome.CorrectedValue,
            CorrectedUnit = outcome.CorrectedUnit,
            OriginalExtractBrix = outcome.OriginalExtractBrix,
            State = outcome.State,
            UnavailableReason = outcome.UnavailableReason,
            CreatedAt = createdAt,
        };
        var dto = new BrewMeasurementCorrection(
            id,
            outcome.MeasurementRevisionId,
            outcome.FormulaKey,
            outcome.FormulaVersion,
            outcome.State,
            outcome.CorrectedValue,
            outcome.CorrectedUnit,
            outcome.OriginalExtractRevisionId,
            outcome.OriginalExtractBrix,
            outcome.UnavailableReason,
            createdAt
        );
        return (row, dto);
    }

    private async Task<(
        OwnedMeasurementCurrentRevisionProjection? Projection,
        CommandError? Error
    )> LoadOwnedTargetProjectionAsync(
        Guid ownerId,
        Guid sessionId,
        Guid measurementId,
        Guid expectedCurrentRevisionId,
        CancellationToken cancellationToken
    )
    {
        var rows = await BuildOwnedMeasurementCurrentRevisionBatchQueryable(
                this.unitOfWork.GetTable<BrewMeasurementRow>(),
                this.unitOfWork.GetTable<MeasurementRevisionRow>(),
                ownerId,
                sessionId,
                [measurementId]
            )
            .ToListAsync(cancellationToken);

        if (rows.Count == 0)
        {
            var exists = await this
                .unitOfWork.GetTable<BrewMeasurementRow>()
                .AsNoTracking()
                .AnyAsync(
                    m =>
                        m.UserId == ownerId
                        && m.BrewSessionId == sessionId
                        && m.Id == measurementId,
                    cancellationToken
                );
            return exists
                ? (null, new CommandError(CommandFailureKind.InvalidData, "CurrentRevisionId"))
                : (null, new CommandError(CommandFailureKind.NotFound, "MeasurementId"));
        }

        var row = rows[0];
        if (row.RevisionNumber < 1)
        {
            return (null, new CommandError(CommandFailureKind.InvalidData, "CurrentRevisionId"));
        }

        if (row.IsVoid)
        {
            return (null, new CommandError(CommandFailureKind.Conflict, "MeasurementId"));
        }

        if (row.RevisionId != expectedCurrentRevisionId)
        {
            return (
                null,
                new CommandError(CommandFailureKind.Conflict, "ExpectedCurrentRevisionId")
            );
        }

        return (row, null);
    }

    private async Task<(
        Dictionary<string, OwnedMeasurementCurrentRevisionProjection>? ProjectionsByRole,
        CommandError? Error
    )> LoadValidatedSelectedProjectionsAsync(
        Guid ownerId,
        Guid sessionId,
        IReadOnlyList<(string Role, Guid MeasurementId)> roleTargets,
        CancellationToken cancellationToken
    )
    {
        var result = new Dictionary<string, OwnedMeasurementCurrentRevisionProjection>(
            StringComparer.Ordinal
        );
        if (roleTargets.Count == 0)
        {
            return (result, null);
        }

        var distinctIds = roleTargets.Select(x => x.MeasurementId).Distinct().ToList();
        var loaded = await BuildOwnedMeasurementCurrentRevisionBatchQueryable(
                this.unitOfWork.GetTable<BrewMeasurementRow>(),
                this.unitOfWork.GetTable<MeasurementRevisionRow>(),
                ownerId,
                sessionId,
                distinctIds
            )
            .ToListAsync(cancellationToken);

        var byMeasurementId = loaded.ToDictionary(x => x.MeasurementId);
        foreach (var (role, measId) in roleTargets)
        {
            if (
                !byMeasurementId.TryGetValue(measId, out var proj)
                || proj.RevisionNumber < 1
                || proj.IsVoid
                || !BrewMeasurementRoleRules.IsCompatible(
                    role,
                    proj.Kind,
                    proj.Stage,
                    proj.FermentationContext
                )
            )
            {
                return (null, new CommandError(CommandFailureKind.InvalidData, "Selections"));
            }

            result[role] = proj;
        }

        return (result, null);
    }

    private async Task<CommandError?> CommitMeasurementMutationAsync(
        IUnitOfWorkTransaction transaction,
        BrewSessionRow session,
        Guid ownerId,
        long nextSessionVersion,
        DateTimeOffset now,
        bool shouldRecalculate,
        IReadOnlyDictionary<Guid, Guid>? operationCreatedCorrectionIdsByRevisionId,
        DomainAuditRow audit,
        CancellationToken cancellationToken
    )
    {
        try
        {
            await this.unitOfWork.SaveChangesAsync(cancellationToken);
            if (shouldRecalculate)
            {
                var recalcResult =
                    await this.actualResultAutoRecalculator.ApplyAfterDomainFlushAsync(
                        session,
                        new BrewActualResultWriteContext(
                            ownerId,
                            session.Id,
                            nextSessionVersion,
                            now,
                            operationCreatedCorrectionIdsByRevisionId
                        ),
                        cancellationToken
                    );
                if (!recalcResult.IsSuccess)
                {
                    audit.Details?.Dispose();
                    await transaction.DisposeAsync();
                    return recalcResult.Error
                        ?? new CommandError(CommandFailureKind.InvalidData, "Calculation");
                }
            }

            await transaction.CommitAsync(cancellationToken);
            return null;
        }
        catch (DbUpdateConcurrencyException)
        {
            audit.Details?.Dispose();
            return new CommandError(
                CommandFailureKind.Conflict,
                "ExpectedSessionConcurrencyVersion"
            );
        }
        catch (DbUpdateException exception)
            when (exception.GetBaseException()
                    is PostgresException
                    {
                        SqlState: PostgresErrorCodes.UniqueViolation,
                        ConstraintName: idempotencyUniqueConstraint
                    }
            )
        {
            audit.Details?.Dispose();
            return new CommandError(CommandFailureKind.Conflict, "IdempotencyKey");
        }
        catch
        {
            audit.Details?.Dispose();
            throw;
        }
    }

    private static string FormatCorrectionEventDescription(
        string kind,
        BrewMeasurementCorrectionOutcome outcome
    ) =>
        string.Equals(outcome.State, "Calculated", StringComparison.Ordinal)
            ? string.Format(
                CultureInfo.InvariantCulture,
                "Computed {0} correction: {1} {2} ({3} {4}).",
                kind,
                outcome.CorrectedValue,
                outcome.CorrectedUnit,
                outcome.FormulaKey,
                outcome.FormulaVersion
            )
            : string.Format(
                CultureInfo.InvariantCulture,
                "Recorded unavailable {0} correction ({1} {2}: {3}).",
                kind,
                outcome.FormulaKey,
                outcome.FormulaVersion,
                outcome.UnavailableReason
            );
}
