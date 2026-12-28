using System.Globalization;
using System.Text.Json;
using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.BrewSessions.Models.Commands;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed partial class BrewSessionPostBrewWriteRepository : IBrewSessionPostBrewWriteRepository
{
    private const string transitionOperationKind = "BrewSessionTransitionStage";
    private const string transferOperationKind = "BrewSessionRecordEquipmentTransfer";
    private const string packagingOperationKind = "BrewSessionRecordPackaging";
    private const string completeOperationKind = "BrewSessionComplete";
    private const string cancelOperationKind = "BrewSessionCancel";

    private const string auditEntityKind = "BrewSession";
    private const string transitionAuditAction = "BrewSessionStageTransitioned";
    private const string transferAuditAction = "BrewSessionEquipmentTransferRecorded";
    private const string packagingAuditAction = "BrewSessionPackagingRecorded";
    private const string completeAuditAction = "BrewSessionCompleted";
    private const string cancelAuditAction = "BrewSessionCancelled";

    private const string statusBrewing = "Brewing";
    private const string statusFermenting = "Fermenting";
    private const string statusPackaging = "Packaging";
    private const string statusCompleted = "Completed";
    private const string statusCancelled = "Cancelled";

    private const string stepStatusPending = "Pending";
    private const string stepStatusActive = "Active";
    private const string stepStatusCompleted = "Completed";

    private readonly IUnitOfWork unitOfWork;
    private readonly BrewBotDbContext dbContext;
    private readonly IBrewActualResultAutoRecalculator actualResultAutoRecalculator;
    private readonly TimeProvider timeProvider;
    private readonly IBrewSessionCancellationConfirmationContext cancellationConfirmationContext;

    public BrewSessionPostBrewWriteRepository(
        IUnitOfWork unitOfWork,
        BrewBotDbContext dbContext,
        IBrewActualResultAutoRecalculator actualResultAutoRecalculator,
        TimeProvider timeProvider,
        IBrewSessionCancellationConfirmationContext? cancellationConfirmationContext = null
    )
    {
        this.unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
        this.dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        this.actualResultAutoRecalculator =
            actualResultAutoRecalculator
            ?? throw new ArgumentNullException(nameof(actualResultAutoRecalculator));
        this.timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
        this.cancellationConfirmationContext =
            cancellationConfirmationContext
            ?? new UnavailableBrewSessionCancellationConfirmationContext();
    }

    public async Task<CommandResult<TransitionBrewSessionStageResult>> TransitionStageAsync(
        Guid ownerId,
        PreparedTransitionBrewSessionStage command,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidateOwner(ownerId);
        ArgumentNullException.ThrowIfNull(command);

        await using var transaction = await BrewSessionTransactionGuard.BeginCleanTransactionAsync(
            this.dbContext,
            this.unitOfWork,
            cancellationToken
        );

        var (replayDoc, replayOp, earlyError) = await this.TryBeginOperationAsync(
            ownerId,
            command.BrewSessionId,
            command.IdempotencyKey,
            transitionOperationKind,
            command.RequestHash,
            command.ExpectedSessionConcurrencyVersion,
            transitionAuditAction,
            acquireStockLock: false,
            acquirePlanLock: false,
            acquireSessionLock: true,
            transaction,
            cancellationToken,
            acquireEquipmentLock: command.FillEquipmentId.HasValue
        );
        if (earlyError is not null)
        {
            return CommandResult<TransitionBrewSessionStageResult>.Failure(earlyError);
        }

        if (replayDoc is not null && replayOp is not null)
        {
            using (replayDoc)
            {
                if (
                    !BrewSessionPostBrewAuditSnapshots.TryParseTransitionStageAudit(
                        replayDoc,
                        replayOp.Id,
                        replayOp.CommittedAt!.Value,
                        out var replayResult
                    )
                    || replayResult is null
                    || !IsValidTransitionReplay(replayResult, command, replayOp.Id)
                )
                {
                    await transaction.RollbackCleanAsync(cancellationToken);
                    return CommandResult<TransitionBrewSessionStageResult>.Failure(
                        new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey")
                    );
                }

                await transaction.RollbackCleanAsync(cancellationToken);
                return CommandResult<TransitionBrewSessionStageResult>.Success(replayResult);
            }
        }

        var (session, sessionErr) = await this.LoadOwnedSessionForUpdateAsync(
            ownerId,
            command.BrewSessionId,
            command.ExpectedSessionConcurrencyVersion,
            requireActiveStatus: true,
            cancellationToken
        );
        if (sessionErr is not null)
        {
            return await RollbackCleanAndFailAsync<TransitionBrewSessionStageResult>(
                transaction,
                sessionErr,
                cancellationToken
            );
        }

        var previousStatus = session!.Status;
        if (!IsAllowedStageTransition(previousStatus, command.TargetStatus, command.StageKind))
        {
            return await RollbackCleanAndFailAsync<TransitionBrewSessionStageResult>(
                transaction,
                new CommandError(CommandFailureKind.Conflict, "Status"),
                cancellationToken
            );
        }

        var now = InventoryAuditJson.TruncateToUtcMicroseconds(this.timeProvider.GetUtcNow());
        var effectiveOccurredAt = command.OccurredAt ?? now;
        if (effectiveOccurredAt < session.StartedAt)
        {
            return await RollbackCleanAndFailAsync<TransitionBrewSessionStageResult>(
                transaction,
                new CommandError(CommandFailureKind.InvalidRequest, "OccurredAt"),
                cancellationToken
            );
        }

        List<BrewSessionStepRow>? stepRows = null;
        BrewSessionStepRow? completeStep = null;
        BrewSessionStepRow? startStep = null;
        Dictionary<Guid, BrewSessionProgressReadRepository.PlanStepTargetProjection>? planStepMap =
            null;

        if (command.CompleteStepId.HasValue || command.StartStepId.HasValue)
        {
            stepRows = await this
                .unitOfWork.GetTable<BrewSessionStepRow>()
                .Where(s => s.UserId == ownerId && s.BrewSessionId == session.Id)
                .OrderBy(s => s.Position)
                .ThenBy(s => s.Id)
                .ToListAsync(cancellationToken);

            if (command.CompleteStepId.HasValue)
            {
                completeStep = stepRows.SingleOrDefault(s => s.Id == command.CompleteStepId.Value);
                if (completeStep is null)
                {
                    return await RollbackCleanAndFailAsync<TransitionBrewSessionStageResult>(
                        transaction,
                        new CommandError(CommandFailureKind.NotFound, "CompleteStepId"),
                        cancellationToken
                    );
                }

                if (
                    !string.Equals(completeStep.Status, stepStatusActive, StringComparison.Ordinal)
                    && !string.Equals(
                        completeStep.Status,
                        stepStatusPending,
                        StringComparison.Ordinal
                    )
                )
                {
                    return await RollbackCleanAndFailAsync<TransitionBrewSessionStageResult>(
                        transaction,
                        new CommandError(CommandFailureKind.Conflict, "CompleteStepId"),
                        cancellationToken
                    );
                }

                if (
                    completeStep.ActualStartAt.HasValue
                    && effectiveOccurredAt < completeStep.ActualStartAt.Value
                )
                {
                    return await RollbackCleanAndFailAsync<TransitionBrewSessionStageResult>(
                        transaction,
                        new CommandError(CommandFailureKind.InvalidRequest, "OccurredAt"),
                        cancellationToken
                    );
                }

                var effectiveEstimatedStart = completeStep.ActualStartAt ?? effectiveOccurredAt;
                if (
                    !completeStep.EstimatedStartAt.HasValue
                    && completeStep.EstimatedEndAt.HasValue
                    && completeStep.EstimatedEndAt.Value < effectiveEstimatedStart
                )
                {
                    return await RollbackCleanAndFailAsync<TransitionBrewSessionStageResult>(
                        transaction,
                        new CommandError(CommandFailureKind.InvalidData, "EstimatedEndAt"),
                        cancellationToken
                    );
                }

                if (completeStep.ConcurrencyVersion == long.MaxValue)
                {
                    return await RollbackCleanAndFailAsync<TransitionBrewSessionStageResult>(
                        transaction,
                        new CommandError(CommandFailureKind.Conflict, "CompleteStepId"),
                        cancellationToken
                    );
                }
            }

            if (command.StartStepId.HasValue)
            {
                startStep = stepRows.SingleOrDefault(s => s.Id == command.StartStepId.Value);
                if (startStep is null)
                {
                    return await RollbackCleanAndFailAsync<TransitionBrewSessionStageResult>(
                        transaction,
                        new CommandError(CommandFailureKind.NotFound, "StartStepId"),
                        cancellationToken
                    );
                }

                if (!string.Equals(startStep.Status, stepStatusPending, StringComparison.Ordinal))
                {
                    return await RollbackCleanAndFailAsync<TransitionBrewSessionStageResult>(
                        transaction,
                        new CommandError(CommandFailureKind.Conflict, "StartStepId"),
                        cancellationToken
                    );
                }

                if (startStep.ConcurrencyVersion == long.MaxValue)
                {
                    return await RollbackCleanAndFailAsync<TransitionBrewSessionStageResult>(
                        transaction,
                        new CommandError(CommandFailureKind.Conflict, "StartStepId"),
                        cancellationToken
                    );
                }
            }

            planStepMap = await this.LoadPlanStepTargetMapAsync(
                ownerId,
                session.BrewPlanId,
                session.PlanRevisionId,
                cancellationToken
            );
        }

        EquipmentRow? fillEquipment = null;
        if (command.FillEquipmentId.HasValue)
        {
            var (eqRow, eqErr) = await this.LoadOwnedActiveEquipmentAsync(
                ownerId,
                command.FillEquipmentId.Value,
                "FillEquipmentId",
                cancellationToken
            );
            if (eqErr is not null)
            {
                return await RollbackCleanAndFailAsync<TransitionBrewSessionStageResult>(
                    transaction,
                    eqErr,
                    cancellationToken
                );
            }

            fillEquipment = eqRow;
            if (
                command.FillPlanEquipmentId.HasValue
                && !await this.PlanEquipmentMatchesAsync(
                    ownerId,
                    session.BrewPlanId,
                    session.PlanRevisionId,
                    command.FillPlanEquipmentId.Value,
                    fillEquipment!.Id,
                    cancellationToken
                )
            )
            {
                return await RollbackCleanAndFailAsync<TransitionBrewSessionStageResult>(
                    transaction,
                    new CommandError(CommandFailureKind.NotFound, "FillPlanEquipmentId"),
                    cancellationToken
                );
            }
        }

        var warnings = new List<BrewSessionPostBrewWarning>();
        if (fillEquipment is not null)
        {
            await this.AppendEquipmentWarningsAsync(
                ownerId,
                fillEquipment,
                requestedVolumeMl: null,
                warnings,
                cancellationToken
            );
        }

        if (
            stepRows is not null
            && planStepMap is not null
            && (completeStep is not null || startStep is not null)
        )
        {
            var plannedChanges = BuildPlannedStepChanges(
                stepRows,
                completeStep,
                startStep,
                planStepMap,
                effectiveOccurredAt
            );

            if (
                stepRows.Any(step =>
                    plannedChanges.ModifiedStepIds.Contains(step.Id)
                    && step.ConcurrencyVersion == long.MaxValue
                )
            )
            {
                return await RollbackCleanAndFailAsync<TransitionBrewSessionStageResult>(
                    transaction,
                    new CommandError(
                        CommandFailureKind.Conflict,
                        "ExpectedSessionConcurrencyVersion"
                    ),
                    cancellationToken
                );
            }

            if (completeStep is not null)
            {
                completeStep.ActualStartAt ??= effectiveOccurredAt;
                completeStep.ActualEndAt = effectiveOccurredAt;
                completeStep.EstimatedStartAt ??= completeStep.ActualStartAt;
                completeStep.Status = stepStatusCompleted;
                completeStep.ConfirmedAt = now;
                completeStep.UpdatedAt = now;
            }

            if (startStep is not null)
            {
                startStep.ActualStartAt = effectiveOccurredAt;
                startStep.Status = stepStatusActive;
                startStep.EstimatedStartAt ??= effectiveOccurredAt;
                startStep.EstimatedEndAt = plannedChanges.StartEstimatedEndAt;
                startStep.ConfirmedAt = now;
                startStep.UpdatedAt = now;
            }

            foreach (var update in plannedChanges.CascadeUpdates)
            {
                update.Row.EstimatedStartAt = update.EstimatedStartAt;
                update.Row.EstimatedEndAt = update.EstimatedEndAt;
                update.Row.UpdatedAt = now;
            }

            foreach (var step in stepRows.Where(s => plannedChanges.ModifiedStepIds.Contains(s.Id)))
            {
                this.AdvanceStepRowVersion(step);
            }
        }

        session.Status = command.TargetStatus;
        session.UpdatedAt = now;
        var nextSessionVersion = this.AdvanceSessionRowVersion(
            session,
            command.ExpectedSessionConcurrencyVersion
        );

        var operationId = Guid.NewGuid();
        var opRow = InventoryOperationPersistence.CreateOperationRow(
            operationId,
            ownerId,
            transitionOperationKind,
            command.IdempotencyKey,
            command.RequestHash,
            now
        );
        opRow.TargetPlanId = session.BrewPlanId;
        opRow.TargetSessionId = session.Id;
        this.unitOfWork.Add(opRow);

        BrewEquipmentUseRow? filledUseRow = null;
        BrewSessionEquipmentUseSummary? filledUseSummary = null;
        if (fillEquipment is not null)
        {
            filledUseRow = new BrewEquipmentUseRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewSessionId = session.Id,
                BrewPlanId = session.BrewPlanId,
                PlanRevisionId = session.PlanRevisionId,
                PlanEquipmentId = command.FillPlanEquipmentId,
                EquipmentId = fillEquipment.Id,
                Role = command.FillRole!,
                NameSnapshot = fillEquipment.Name,
                CapacityMl = fillEquipment.CapacityMl,
                Watts = null,
                StartedAt = effectiveOccurredAt,
                EndedAt = null,
                EndEventId = null,
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            };
            this.unitOfWork.Add(filledUseRow);
            filledUseSummary = ToEquipmentUseSummary(filledUseRow, fillEquipment);
        }

        var eventKind = string.Equals(
            previousStatus,
            command.TargetStatus,
            StringComparison.Ordinal
        )
            ? "StageMilestoneRecorded"
            : "StageTransitioned";
        var description = BuildStageDescription(
            previousStatus,
            command.TargetStatus,
            command.StageKind,
            command.StageName
        );
        using var eventMetadata = BuildStageEventMetadata(command, filledUseRow?.Id);
        var eventRow = new BrewEventRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            BrewSessionId = session.Id,
            OperationId = operationId,
            Kind = eventKind,
            OccurredAt = effectiveOccurredAt,
            Description = description,
            StepId = startStep?.Id ?? completeStep?.Id,
            Metadata = eventMetadata,
            CreatedAt = now,
        };
        this.unitOfWork.Add(eventRow);

        var eventSummary = ToEventSummary(eventRow);
        var result = new TransitionBrewSessionStageResult(
            operationId,
            session.Id,
            previousStatus,
            session.Status,
            nextSessionVersion,
            completeStep is null ? null : ToActualStep(completeStep),
            startStep is null ? null : ToActualStep(startStep),
            filledUseSummary,
            warnings,
            eventSummary,
            now,
            WasReplayed: false
        );

        using var auditDoc = BrewSessionPostBrewAuditSnapshots.CreateTransitionStageAudit(result);
        var auditRow = CreateAuditRow(
            ownerId,
            operationId,
            session.Id,
            transitionAuditAction,
            auditDoc,
            now
        );
        this.unitOfWork.Add(auditRow);

        var saveErr = await this.SaveWithExceptionMappingAsync(cancellationToken);
        if (saveErr is not null)
        {
            return CommandResult<TransitionBrewSessionStageResult>.Failure(saveErr);
        }

        var affectsSelectedBoilStep =
            session.BoilStepId.HasValue
            && (
                (completeStep is not null && completeStep.Id == session.BoilStepId.Value)
                || (startStep is not null && startStep.Id == session.BoilStepId.Value)
            );
        if (affectsSelectedBoilStep)
        {
            var recalcResult = await this.actualResultAutoRecalculator.ApplyAfterDomainFlushAsync(
                session,
                new BrewActualResultWriteContext(ownerId, session.Id, nextSessionVersion, now),
                cancellationToken
            );
            if (!recalcResult.IsSuccess)
            {
                this.DetachIfTracked(auditRow);
                this.DetachIfTracked(eventRow);
                return CommandResult<TransitionBrewSessionStageResult>.Failure(
                    recalcResult.Error
                        ?? new CommandError(CommandFailureKind.InvalidData, "Calculation")
                );
            }
        }

        await transaction.CommitAsync(cancellationToken);
        this.DetachIfTracked(auditRow);
        this.DetachIfTracked(eventRow);

        return CommandResult<TransitionBrewSessionStageResult>.Success(result);
    }

    public async Task<
        CommandResult<RecordBrewEquipmentTransferResult>
    > RecordEquipmentTransferAsync(
        Guid ownerId,
        PreparedRecordBrewEquipmentTransfer command,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidateOwner(ownerId);
        ArgumentNullException.ThrowIfNull(command);

        await using var transaction = await BrewSessionTransactionGuard.BeginCleanTransactionAsync(
            this.dbContext,
            this.unitOfWork,
            cancellationToken
        );

        var (replayDoc, replayOp, earlyError) = await this.TryBeginOperationAsync(
            ownerId,
            command.BrewSessionId,
            command.IdempotencyKey,
            transferOperationKind,
            command.RequestHash,
            command.ExpectedSessionConcurrencyVersion,
            transferAuditAction,
            acquireStockLock: false,
            acquirePlanLock: false,
            acquireSessionLock: true,
            transaction,
            cancellationToken,
            acquireEquipmentLock: command.TargetEquipmentId.HasValue
        );
        if (earlyError is not null)
        {
            return CommandResult<RecordBrewEquipmentTransferResult>.Failure(earlyError);
        }

        if (replayDoc is not null && replayOp is not null)
        {
            using (replayDoc)
            {
                if (
                    !BrewSessionPostBrewAuditSnapshots.TryParseEquipmentTransferAudit(
                        replayDoc,
                        replayOp.Id,
                        replayOp.CommittedAt!.Value,
                        out var replayResult
                    )
                    || replayResult is null
                    || !IsValidTransferReplay(replayResult, command, replayOp.Id)
                )
                {
                    await transaction.RollbackCleanAsync(cancellationToken);
                    return CommandResult<RecordBrewEquipmentTransferResult>.Failure(
                        new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey")
                    );
                }

                await transaction.RollbackCleanAsync(cancellationToken);
                return CommandResult<RecordBrewEquipmentTransferResult>.Success(replayResult);
            }
        }

        var isRelease = string.Equals(command.TransferKind, "Release", StringComparison.Ordinal);
        var (session, sessionErr) = await this.LoadOwnedSessionForUpdateAsync(
            ownerId,
            command.BrewSessionId,
            command.ExpectedSessionConcurrencyVersion,
            requireActiveStatus: !isRelease,
            cancellationToken
        );
        if (sessionErr is not null)
        {
            return await RollbackCleanAndFailAsync<RecordBrewEquipmentTransferResult>(
                transaction,
                sessionErr,
                cancellationToken
            );
        }

        var now = InventoryAuditJson.TruncateToUtcMicroseconds(this.timeProvider.GetUtcNow());
        var effectiveOccurredAt = command.OccurredAt ?? now;
        if (effectiveOccurredAt < session!.StartedAt)
        {
            return await RollbackCleanAndFailAsync<RecordBrewEquipmentTransferResult>(
                transaction,
                new CommandError(CommandFailureKind.InvalidRequest, "OccurredAt"),
                cancellationToken
            );
        }

        BrewEquipmentUseRow? sourceUse = null;
        EquipmentRow? sourceEquipment = null;
        if (command.SourceEquipmentUseId.HasValue)
        {
            sourceUse = await this
                .unitOfWork.GetTable<BrewEquipmentUseRow>()
                .SingleOrDefaultAsync(
                    u =>
                        u.UserId == ownerId
                        && u.BrewSessionId == session.Id
                        && u.Id == command.SourceEquipmentUseId.Value,
                    cancellationToken
                );
            if (sourceUse is null)
            {
                return await RollbackCleanAndFailAsync<RecordBrewEquipmentTransferResult>(
                    transaction,
                    new CommandError(CommandFailureKind.NotFound, "SourceEquipmentUseId"),
                    cancellationToken
                );
            }

            if (sourceUse.EndedAt.HasValue)
            {
                return await RollbackCleanAndFailAsync<RecordBrewEquipmentTransferResult>(
                    transaction,
                    new CommandError(CommandFailureKind.Conflict, "SourceEquipmentUseId"),
                    cancellationToken
                );
            }

            if (sourceUse.ConcurrencyVersion == long.MaxValue)
            {
                return await RollbackCleanAndFailAsync<RecordBrewEquipmentTransferResult>(
                    transaction,
                    new CommandError(CommandFailureKind.Conflict, "SourceEquipmentUseId"),
                    cancellationToken
                );
            }

            if (effectiveOccurredAt < sourceUse.StartedAt)
            {
                return await RollbackCleanAndFailAsync<RecordBrewEquipmentTransferResult>(
                    transaction,
                    new CommandError(CommandFailureKind.InvalidRequest, "OccurredAt"),
                    cancellationToken
                );
            }

            sourceEquipment = await this
                .unitOfWork.GetTable<EquipmentRow>()
                .AsNoTracking()
                .SingleOrDefaultAsync(
                    e => e.UserId == ownerId && e.Id == sourceUse.EquipmentId,
                    cancellationToken
                );
        }

        EquipmentRow? targetEquipment = null;
        if (command.TargetEquipmentId.HasValue)
        {
            if (sourceUse is not null && command.TargetEquipmentId.Value == sourceUse.EquipmentId)
            {
                return await RollbackCleanAndFailAsync<RecordBrewEquipmentTransferResult>(
                    transaction,
                    new CommandError(CommandFailureKind.InvalidRequest, "TargetEquipmentId"),
                    cancellationToken
                );
            }

            var (eqRow, eqErr) = await this.LoadOwnedActiveEquipmentAsync(
                ownerId,
                command.TargetEquipmentId.Value,
                "TargetEquipmentId",
                cancellationToken
            );
            if (eqErr is not null)
            {
                return await RollbackCleanAndFailAsync<RecordBrewEquipmentTransferResult>(
                    transaction,
                    eqErr,
                    cancellationToken
                );
            }

            targetEquipment = eqRow;
            if (
                command.TargetPlanEquipmentId.HasValue
                && !await this.PlanEquipmentMatchesAsync(
                    ownerId,
                    session.BrewPlanId,
                    session.PlanRevisionId,
                    command.TargetPlanEquipmentId.Value,
                    targetEquipment!.Id,
                    cancellationToken
                )
            )
            {
                return await RollbackCleanAndFailAsync<RecordBrewEquipmentTransferResult>(
                    transaction,
                    new CommandError(CommandFailureKind.NotFound, "TargetPlanEquipmentId"),
                    cancellationToken
                );
            }
        }

        var warnings = new List<BrewSessionPostBrewWarning>();
        if (targetEquipment is not null)
        {
            await this.AppendEquipmentWarningsAsync(
                ownerId,
                targetEquipment,
                command.TransferredVolumeMl,
                warnings,
                cancellationToken
            );
        }

        session.UpdatedAt = now;
        var nextSessionVersion = this.AdvanceSessionRowVersion(
            session,
            command.ExpectedSessionConcurrencyVersion
        );

        var operationId = Guid.NewGuid();
        var opRow = InventoryOperationPersistence.CreateOperationRow(
            operationId,
            ownerId,
            transferOperationKind,
            command.IdempotencyKey,
            command.RequestHash,
            now
        );
        opRow.TargetPlanId = session.BrewPlanId;
        opRow.TargetSessionId = session.Id;
        this.unitOfWork.Add(opRow);

        BrewEquipmentUseRow? startedUseRow = null;
        BrewSessionEquipmentUseSummary? startedUseSummary = null;
        if (targetEquipment is not null)
        {
            startedUseRow = new BrewEquipmentUseRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewSessionId = session.Id,
                BrewPlanId = session.BrewPlanId,
                PlanRevisionId = session.PlanRevisionId,
                PlanEquipmentId = command.TargetPlanEquipmentId,
                EquipmentId = targetEquipment.Id,
                Role = command.TargetRole!,
                NameSnapshot = targetEquipment.Name,
                CapacityMl = targetEquipment.CapacityMl,
                Watts = null,
                StartedAt = effectiveOccurredAt,
                EndedAt = null,
                EndEventId = null,
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            };
            this.unitOfWork.Add(startedUseRow);
            startedUseSummary = ToEquipmentUseSummary(startedUseRow, targetEquipment);
        }

        var shouldCloseSource =
            sourceUse is not null
            && (
                string.Equals(command.TransferKind, "FullTransfer", StringComparison.Ordinal)
                || isRelease
            );

        var eventId = Guid.NewGuid();
        BrewSessionEquipmentUseSummary? endedUseSummary = null;
        if (shouldCloseSource && sourceUse is not null)
        {
            endedUseSummary = new BrewSessionEquipmentUseSummary(
                sourceUse.Id,
                sourceUse.EquipmentId,
                sourceUse.PlanEquipmentId,
                sourceUse.Role,
                sourceUse.NameSnapshot,
                sourceEquipment?.Kind,
                sourceEquipment?.OperationalStatus,
                sourceUse.CapacityMl,
                sourceUse.Watts,
                sourceUse.StartedAt,
                effectiveOccurredAt,
                eventId,
                sourceUse.ConcurrencyVersion + 1
            );
        }

        using var eventMetadata = BuildTransferEventMetadata(
            command,
            sourceUse?.Id,
            startedUseRow?.Id
        );
        var eventRow = new BrewEventRow
        {
            Id = eventId,
            UserId = ownerId,
            BrewSessionId = session.Id,
            OperationId = operationId,
            Kind = isRelease ? "EquipmentReleased" : "EquipmentTransfer",
            OccurredAt = effectiveOccurredAt,
            Description = BuildTransferDescription(
                command.TransferKind,
                sourceUse?.NameSnapshot,
                targetEquipment?.Name
            ),
            Metadata = eventMetadata,
            CreatedAt = now,
        };
        this.unitOfWork.Add(eventRow);

        var eventSummary = ToEventSummary(eventRow);
        var result = new RecordBrewEquipmentTransferResult(
            operationId,
            session.Id,
            session.Status,
            nextSessionVersion,
            command.TransferKind,
            endedUseSummary,
            startedUseSummary,
            warnings,
            eventSummary,
            now,
            WasReplayed: false
        );

        using var auditDoc = BrewSessionPostBrewAuditSnapshots.CreateEquipmentTransferAudit(result);
        var auditRow = CreateAuditRow(
            ownerId,
            operationId,
            session.Id,
            transferAuditAction,
            auditDoc,
            now
        );
        this.unitOfWork.Add(auditRow);

        // Phase 1: flush BrewEventRow + DomainOperationRow + new BrewEquipmentUseRow before setting end_event_id.
        var saveErr1 = await this.SaveWithExceptionMappingAsync(cancellationToken);
        if (saveErr1 is not null)
        {
            return CommandResult<RecordBrewEquipmentTransferResult>.Failure(saveErr1);
        }

        if (shouldCloseSource && sourceUse is not null)
        {
            // Phase 2: link NOT DEFERRABLE fk_brew_equipment_use_user_id_brew_session_id_end_event_id.
            sourceUse.EndedAt = effectiveOccurredAt;
            sourceUse.EndEventId = eventId;
            sourceUse.UpdatedAt = now;
            this.AdvanceEquipmentUseRowVersion(sourceUse);
            var saveErr2 = await this.SaveWithExceptionMappingAsync(cancellationToken);
            if (saveErr2 is not null)
            {
                return CommandResult<RecordBrewEquipmentTransferResult>.Failure(saveErr2);
            }
        }

        await transaction.CommitAsync(cancellationToken);
        this.DetachIfTracked(auditRow);
        this.DetachIfTracked(eventRow);

        return CommandResult<RecordBrewEquipmentTransferResult>.Success(result);
    }

    private static void ValidateOwner(Guid ownerId)
    {
        if (ownerId == Guid.Empty)
        {
            throw new ArgumentException("Owner id must not be empty.", nameof(ownerId));
        }
    }

    private static bool IsActiveSessionStatus(string status) =>
        string.Equals(status, statusBrewing, StringComparison.Ordinal)
        || string.Equals(status, statusFermenting, StringComparison.Ordinal)
        || string.Equals(status, statusPackaging, StringComparison.Ordinal);

    private static bool IsAllowedStageTransition(
        string currentStatus,
        string targetStatus,
        string? stageKind
    )
    {
        if (string.Equals(currentStatus, statusBrewing, StringComparison.Ordinal))
        {
            return string.Equals(targetStatus, statusFermenting, StringComparison.Ordinal)
                || string.Equals(targetStatus, statusPackaging, StringComparison.Ordinal);
        }

        if (string.Equals(currentStatus, statusFermenting, StringComparison.Ordinal))
        {
            if (string.Equals(targetStatus, statusPackaging, StringComparison.Ordinal))
            {
                return true;
            }

            return string.Equals(targetStatus, statusFermenting, StringComparison.Ordinal)
                && stageKind is not null;
        }

        if (string.Equals(currentStatus, statusPackaging, StringComparison.Ordinal))
        {
            return string.Equals(targetStatus, statusPackaging, StringComparison.Ordinal)
                && stageKind is not null;
        }

        return false;
    }

    private static bool TryGetExpectedNextSessionVersion(
        long expectedSessionConcurrencyVersion,
        out long nextSessionConcurrencyVersion
    )
    {
        if (
            expectedSessionConcurrencyVersion < 1L
            || expectedSessionConcurrencyVersion == long.MaxValue
        )
        {
            nextSessionConcurrencyVersion = 0L;
            return false;
        }

        nextSessionConcurrencyVersion = checked(expectedSessionConcurrencyVersion + 1L);
        return true;
    }

    private static bool IsValidTransitionReplay(
        TransitionBrewSessionStageResult result,
        PreparedTransitionBrewSessionStage command,
        Guid operationId
    )
    {
        if (
            !TryGetExpectedNextSessionVersion(
                command.ExpectedSessionConcurrencyVersion,
                out var expectedNextVersion
            )
        )
        {
            return false;
        }

        var expectedEventKind = string.Equals(
            result.PreviousStatus,
            result.SessionStatus,
            StringComparison.Ordinal
        )
            ? "StageMilestoneRecorded"
            : "StageTransitioned";

        return result.BrewSessionId == command.BrewSessionId
            && result.SessionConcurrencyVersion == expectedNextVersion
            && IsActiveSessionStatus(result.PreviousStatus)
            && string.Equals(result.SessionStatus, command.TargetStatus, StringComparison.Ordinal)
            && IsAllowedStageTransition(
                result.PreviousStatus,
                command.TargetStatus,
                command.StageKind
            )
            && result.RecordedEvent.OperationId == operationId
            && string.Equals(
                result.RecordedEvent.Kind,
                expectedEventKind,
                StringComparison.Ordinal
            );
    }

    private static bool IsValidTransferReplay(
        RecordBrewEquipmentTransferResult result,
        PreparedRecordBrewEquipmentTransfer command,
        Guid operationId
    )
    {
        if (
            !TryGetExpectedNextSessionVersion(
                command.ExpectedSessionConcurrencyVersion,
                out var expectedNextVersion
            )
        )
        {
            return false;
        }

        var isKnownTransferKind =
            string.Equals(result.TransferKind, "Fill", StringComparison.Ordinal)
            || string.Equals(result.TransferKind, "FullTransfer", StringComparison.Ordinal)
            || string.Equals(result.TransferKind, "PartialTransfer", StringComparison.Ordinal)
            || string.Equals(result.TransferKind, "Release", StringComparison.Ordinal);
        if (
            !isKnownTransferKind
            || !string.Equals(result.TransferKind, command.TransferKind, StringComparison.Ordinal)
        )
        {
            return false;
        }

        var isRelease = string.Equals(result.TransferKind, "Release", StringComparison.Ordinal);
        var isAllowedStatus = isRelease
            ? IsActiveSessionStatus(result.SessionStatus)
                || string.Equals(result.SessionStatus, statusCompleted, StringComparison.Ordinal)
                || string.Equals(result.SessionStatus, statusCancelled, StringComparison.Ordinal)
            : IsActiveSessionStatus(result.SessionStatus);
        var expectedEventKind = isRelease ? "EquipmentReleased" : "EquipmentTransfer";

        if (
            result.BrewSessionId != command.BrewSessionId
            || result.SessionConcurrencyVersion != expectedNextVersion
            || !isAllowedStatus
            || result.RecordedEvent.OperationId != operationId
            || !string.Equals(
                result.RecordedEvent.Kind,
                expectedEventKind,
                StringComparison.Ordinal
            )
        )
        {
            return false;
        }

        return result.TransferKind switch
        {
            "Release" => command.SourceEquipmentUseId.HasValue
                && result.StartedEquipmentUse is null
                && IsValidEndedUseForTransfer(
                    result.EndedEquipmentUse,
                    command.SourceEquipmentUseId.Value,
                    result.RecordedEvent
                ),
            "Fill" => result.EndedEquipmentUse is null
                && command.TargetEquipmentId.HasValue
                && result.StartedEquipmentUse is not null
                && result.StartedEquipmentUse.EquipmentId == command.TargetEquipmentId.Value,
            "FullTransfer" => command.SourceEquipmentUseId.HasValue
                && IsValidEndedUseForTransfer(
                    result.EndedEquipmentUse,
                    command.SourceEquipmentUseId.Value,
                    result.RecordedEvent
                )
                && command.TargetEquipmentId.HasValue
                && result.StartedEquipmentUse is not null
                && result.StartedEquipmentUse.EquipmentId == command.TargetEquipmentId.Value,
            "PartialTransfer" => result.EndedEquipmentUse is null
                && command.TargetEquipmentId.HasValue
                && result.StartedEquipmentUse is not null
                && result.StartedEquipmentUse.EquipmentId == command.TargetEquipmentId.Value,
            _ => false,
        };
    }

    private static bool IsValidEndedUseForTransfer(
        BrewSessionEquipmentUseSummary? endedUse,
        Guid expectedSourceUseId,
        BrewSessionEventSummary recordedEvent
    ) =>
        endedUse is not null
        && endedUse.EquipmentUseId == expectedSourceUseId
        && endedUse.EndedAt.HasValue
        && recordedEvent.OccurredAt.HasValue
        && InventoryAuditJson.TruncateToUtcMicroseconds(endedUse.EndedAt.Value)
            == InventoryAuditJson.TruncateToUtcMicroseconds(recordedEvent.OccurredAt.Value)
        && endedUse.EndEventId == recordedEvent.EventId
        && endedUse.ConcurrencyVersion >= 2L;

    private static bool IsValidPackagingReplay(
        RecordBrewPackagingResult result,
        PreparedRecordBrewPackaging command,
        Guid operationId
    )
    {
        if (
            !TryGetExpectedNextSessionVersion(
                command.ExpectedSessionConcurrencyVersion,
                out var expectedNextVersion
            )
        )
        {
            return false;
        }

        var previousIsActive = IsActiveSessionStatus(result.PreviousStatus);
        var previousIsCompleted = string.Equals(
            result.PreviousStatus,
            statusCompleted,
            StringComparison.Ordinal
        );
        if (!previousIsActive && !previousIsCompleted)
        {
            return false;
        }

        var isStatusTransitionValid = command.TransitionToPackaging
            ? previousIsActive
                && string.Equals(result.SessionStatus, statusPackaging, StringComparison.Ordinal)
            : string.Equals(result.SessionStatus, result.PreviousStatus, StringComparison.Ordinal);

        return result.BrewSessionId == command.BrewSessionId
            && result.SessionConcurrencyVersion == expectedNextVersion
            && isStatusTransitionValid
            && result.RecordedEvent.OperationId == operationId
            && string.Equals(
                result.RecordedEvent.Kind,
                "PackagingRecorded",
                StringComparison.Ordinal
            )
            && IsValidPackagingAddedEntries(result.AddedEntries, command.Entries, operationId);
    }

    private static bool IsValidPackagingAddedEntries(
        IReadOnlyList<BrewSessionPackagingEntrySummary> addedEntries,
        IReadOnlyList<BrewPackagingEntryInput> expectedEntries,
        Guid operationId
    )
    {
        if (expectedEntries.Count == 0 || addedEntries.Count != expectedEntries.Count)
        {
            return false;
        }

        for (var i = 0; i < expectedEntries.Count; i++)
        {
            var actual = addedEntries[i];
            var expected = expectedEntries[i];
            if (
                actual.OperationId != operationId
                || !string.Equals(
                    actual.ContainerKind,
                    expected.ContainerKind,
                    StringComparison.Ordinal
                )
                || actual.FilledCount != expected.FilledCount
                || actual.NominalVolumeMl != expected.NominalVolumeMl
                || actual.LineTotalVolumeMl != expected.FilledCount * expected.NominalVolumeMl
            )
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsValidCompleteReplay(
        CompleteBrewSessionResult result,
        PreparedCompleteBrewSession command,
        Guid operationId,
        Guid? operationTargetPlanId,
        DateTimeOffset committedAt
    )
    {
        if (
            !TryGetExpectedNextSessionVersion(
                command.ExpectedSessionConcurrencyVersion,
                out var expectedNextVersion
            )
        )
        {
            return false;
        }

        var expectedCompletedAt = InventoryAuditJson.TruncateToUtcMicroseconds(
            command.CompletedAt ?? committedAt
        );

        return result.BrewSessionId == command.BrewSessionId
            && operationTargetPlanId == result.BrewPlanId
            && result.SessionConcurrencyVersion == expectedNextVersion
            && IsActiveSessionStatus(result.PreviousStatus)
            && string.Equals(result.SessionStatus, statusCompleted, StringComparison.Ordinal)
            && string.Equals(result.PlanStatus, statusCompleted, StringComparison.Ordinal)
            && result.PlanConcurrencyVersion >= 2L
            && InventoryAuditJson.TruncateToUtcMicroseconds(result.CompletedAt)
                == expectedCompletedAt
            && result.RecordedEvent.OperationId == operationId
            && string.Equals(
                result.RecordedEvent.Kind,
                "SessionCompleted",
                StringComparison.Ordinal
            )
            && result.RecordedEvent.OccurredAt.HasValue
            && InventoryAuditJson.TruncateToUtcMicroseconds(result.RecordedEvent.OccurredAt.Value)
                == expectedCompletedAt;
    }

    private static bool IsValidCancelReplay(
        CancelBrewSessionResult result,
        PreparedCancelBrewSession command,
        Guid operationId,
        Guid? operationTargetPlanId,
        DateTimeOffset committedAt
    )
    {
        if (
            !TryGetExpectedNextSessionVersion(
                command.ExpectedSessionConcurrencyVersion,
                out var expectedNextVersion
            )
        )
        {
            return false;
        }

        var expectedCancelledAt = InventoryAuditJson.TruncateToUtcMicroseconds(
            command.CancelledAt ?? committedAt
        );

        return result.Cancelled
            && !result.RequiresUsageReviewConfirmation
            && result.CancelledAt.HasValue
            && InventoryAuditJson.TruncateToUtcMicroseconds(result.CancelledAt.Value)
                == expectedCancelledAt
            && result.RecordedEvent is not null
            && result.BrewSessionId == command.BrewSessionId
            && operationTargetPlanId == result.BrewPlanId
            && result.SessionConcurrencyVersion == expectedNextVersion
            && IsActiveSessionStatus(result.PreviousStatus)
            && string.Equals(result.SessionStatus, statusCancelled, StringComparison.Ordinal)
            && string.Equals(result.PlanStatus, statusCancelled, StringComparison.Ordinal)
            && result.PlanConcurrencyVersion is >= 2L
            && result.RecordedEvent.OperationId == operationId
            && string.Equals(
                result.RecordedEvent.Kind,
                "SessionCancelled",
                StringComparison.Ordinal
            )
            && result.RecordedEvent.OccurredAt.HasValue
            && InventoryAuditJson.TruncateToUtcMicroseconds(result.RecordedEvent.OccurredAt.Value)
                == expectedCancelledAt;
    }

    private async Task<CommandError?> SaveWithExceptionMappingAsync(
        CancellationToken cancellationToken
    )
    {
        try
        {
            await this.unitOfWork.SaveChangesAsync(cancellationToken);
            return null;
        }
        catch (DbUpdateConcurrencyException)
        {
            return new CommandError(
                CommandFailureKind.Conflict,
                "ExpectedSessionConcurrencyVersion"
            );
        }
        catch (DbUpdateException ex)
            when (ex.InnerException is PostgresException pg
                && pg.SqlState == PostgresErrorCodes.UniqueViolation
                && string.Equals(
                    pg.ConstraintName,
                    "uq_domain_operation_idempotency",
                    StringComparison.Ordinal
                )
            )
        {
            return new CommandError(CommandFailureKind.Conflict, "IdempotencyKey");
        }
    }

    private static async Task<CommandResult<T>> RollbackCleanAndFailAsync<T>(
        IUnitOfWorkTransaction transaction,
        CommandError error,
        CancellationToken cancellationToken
    )
        where T : class
    {
        await transaction.RollbackCleanAsync(cancellationToken);
        return CommandResult<T>.Failure(error);
    }

    private void DetachIfTracked(object entity)
    {
        var entry = this.dbContext.Entry(entity);
        if (entry.State != EntityState.Detached)
        {
            entry.State = EntityState.Detached;
        }
    }

    private async Task<(
        JsonDocument? AuditDoc,
        InventoryOperationPersistence.ExistingOperation? ExistingOp,
        CommandError? Error
    )> TryBeginOperationAsync(
        Guid ownerId,
        Guid expectedSessionId,
        string idempotencyKey,
        string operationKind,
        string requestHash,
        long expectedSessionConcurrencyVersion,
        string auditAction,
        bool acquireStockLock,
        bool acquirePlanLock,
        bool acquireSessionLock,
        IUnitOfWorkTransaction transaction,
        CancellationToken cancellationToken,
        bool acquireEquipmentLock = false
    )
    {
        await InventoryWriteLocks.AcquireIdempotencyLockAsync(
            this.dbContext,
            ownerId,
            idempotencyKey,
            cancellationToken
        );

        var existing = await InventoryOperationPersistence.LookupExistingOperationAsync(
            this.unitOfWork,
            ownerId,
            idempotencyKey,
            cancellationToken
        );

        if (existing is not null)
        {
            var replayError = InventoryOperationPersistence.ValidateReplayHeader(
                existing,
                operationKind,
                requestHash,
                expectedSessionConcurrencyVersion
            );
            if (replayError is not null)
            {
                await transaction.RollbackCleanAsync(cancellationToken);
                return (null, null, replayError);
            }

            if (existing.TargetSessionId != expectedSessionId)
            {
                await transaction.RollbackCleanAsync(cancellationToken);
                return (
                    null,
                    null,
                    new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey")
                );
            }

            var audits = await this
                .unitOfWork.GetTable<DomainAuditRow>()
                .AsNoTracking()
                .Where(a =>
                    a.UserId == ownerId
                    && a.OperationId == existing.Id
                    && a.EntityKind == auditEntityKind
                    && a.Action == auditAction
                )
                .Select(a => new { a.EntityId, a.Details })
                .ToListAsync(cancellationToken);

            if (
                audits.Count != 1
                || audits[0].Details is null
                || audits[0].EntityId != expectedSessionId
            )
            {
                foreach (var audit in audits)
                {
                    audit.Details?.Dispose();
                }

                await transaction.RollbackCleanAsync(cancellationToken);
                return (
                    null,
                    null,
                    new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey")
                );
            }

            return (audits[0].Details, existing, null);
        }

        if (acquireStockLock)
        {
            await InventoryWriteLocks.AcquireOwnerStockLockAsync(
                this.dbContext,
                ownerId,
                cancellationToken
            );
        }

        if (acquirePlanLock)
        {
            await BrewPlanWriteLocks.AcquireOwnerPlanLockAsync(
                this.dbContext,
                ownerId,
                cancellationToken
            );
        }

        if (acquireEquipmentLock)
        {
            await EquipmentWriteLocks.AcquireOwnerEquipmentLockAsync(
                this.dbContext,
                ownerId,
                cancellationToken
            );
        }

        if (acquireSessionLock)
        {
            await BrewSessionWriteLocks.AcquireOwnerSessionLockAsync(
                this.dbContext,
                ownerId,
                cancellationToken
            );
        }

        return (null, null, null);
    }

    private async Task<(
        BrewSessionRow? Session,
        CommandError? Error
    )> LoadOwnedSessionForUpdateAsync(
        Guid ownerId,
        Guid brewSessionId,
        long expectedConcurrencyVersion,
        bool requireActiveStatus,
        CancellationToken cancellationToken,
        bool asNoTracking = false
    )
    {
        var query = this.unitOfWork.GetTable<BrewSessionRow>();
        if (asNoTracking)
        {
            query = query.AsNoTracking();
        }

        var session = await query.SingleOrDefaultAsync(
            s => s.UserId == ownerId && s.Id == brewSessionId,
            cancellationToken
        );

        if (session is null)
        {
            return (null, new CommandError(CommandFailureKind.NotFound, "BrewSessionId"));
        }

        if (session.ArchivedAt.HasValue)
        {
            return (null, new CommandError(CommandFailureKind.Conflict, "ArchivedAt"));
        }

        if (requireActiveStatus && !IsActiveSessionStatus(session.Status))
        {
            return (null, new CommandError(CommandFailureKind.Conflict, "Status"));
        }

        if (
            session.ConcurrencyVersion == long.MaxValue
            || session.ConcurrencyVersion != expectedConcurrencyVersion
        )
        {
            return (
                null,
                new CommandError(CommandFailureKind.Conflict, "ExpectedSessionConcurrencyVersion")
            );
        }

        return (session, null);
    }

    private async Task<(
        EquipmentRow? Equipment,
        CommandError? Error
    )> LoadOwnedActiveEquipmentAsync(
        Guid ownerId,
        Guid equipmentId,
        string errorField,
        CancellationToken cancellationToken
    )
    {
        var equipment = await this
            .unitOfWork.GetTable<EquipmentRow>()
            .AsNoTracking()
            .SingleOrDefaultAsync(
                e => e.UserId == ownerId && e.Id == equipmentId,
                cancellationToken
            );

        if (equipment is null)
        {
            return (null, new CommandError(CommandFailureKind.NotFound, errorField));
        }

        if (equipment.ArchivedAt.HasValue)
        {
            return (null, new CommandError(CommandFailureKind.Conflict, errorField));
        }

        return (equipment, null);
    }

    private async Task<bool> PlanEquipmentMatchesAsync(
        Guid ownerId,
        Guid brewPlanId,
        Guid planRevisionId,
        Guid planEquipmentId,
        Guid equipmentId,
        CancellationToken cancellationToken
    ) =>
        await this
            .unitOfWork.GetTable<BrewPlanEquipmentRow>()
            .AsNoTracking()
            .AnyAsync(
                pe =>
                    pe.UserId == ownerId
                    && pe.BrewPlanId == brewPlanId
                    && pe.PlanRevisionId == planRevisionId
                    && pe.Id == planEquipmentId
                    && pe.EquipmentId == equipmentId,
                cancellationToken
            );

    private async Task AppendEquipmentWarningsAsync(
        Guid ownerId,
        EquipmentRow equipment,
        decimal? requestedVolumeMl,
        List<BrewSessionPostBrewWarning> warnings,
        CancellationToken cancellationToken
    )
    {
        if (
            string.Equals(equipment.OperationalStatus, "Faulty", StringComparison.Ordinal)
            || string.Equals(equipment.OperationalStatus, "Maintenance", StringComparison.Ordinal)
        )
        {
            warnings.Add(
                new BrewSessionPostBrewWarning(
                    "EquipmentOperationalStatus",
                    $"Equipment '{equipment.Name}' has operational status '{equipment.OperationalStatus}'.",
                    EquipmentId: equipment.Id
                )
            );
        }

        if (requestedVolumeMl.HasValue)
        {
            var limit =
                equipment.FermentationMaxMl ?? equipment.WorkingMaxMl ?? equipment.CapacityMl;
            if (limit.HasValue && requestedVolumeMl.Value > limit.Value)
            {
                warnings.Add(
                    new BrewSessionPostBrewWarning(
                        "EquipmentCapacityExceeded",
                        $"Transferred volume {requestedVolumeMl.Value.ToString("0.##", CultureInfo.InvariantCulture)} ml exceeds capacity limit {limit.Value.ToString("0.##", CultureInfo.InvariantCulture)} ml for '{equipment.Name}'.",
                        EquipmentId: equipment.Id
                    )
                );
            }
        }

        var activeUses = await this
            .unitOfWork.GetTable<BrewEquipmentUseRow>()
            .AsNoTracking()
            .Where(u => u.UserId == ownerId && u.EquipmentId == equipment.Id && u.EndedAt == null)
            .OrderBy(u => u.StartedAt)
            .ThenBy(u => u.Id)
            .Select(u => new { u.Id, u.BrewSessionId })
            .ToListAsync(cancellationToken);

        foreach (var activeUse in activeUses)
        {
            warnings.Add(
                new BrewSessionPostBrewWarning(
                    "EquipmentCurrentlyOccupied",
                    $"Equipment '{equipment.Name}' is already occupied by session {activeUse.BrewSessionId:D}.",
                    EquipmentId: equipment.Id,
                    EquipmentUseId: activeUse.Id,
                    ConflictingSessionId: activeUse.BrewSessionId
                )
            );
        }
    }

    private async Task<
        Dictionary<Guid, BrewSessionProgressReadRepository.PlanStepTargetProjection>
    > LoadPlanStepTargetMapAsync(
        Guid ownerId,
        Guid brewPlanId,
        Guid planRevisionId,
        CancellationToken cancellationToken
    )
    {
        var items = await BrewSessionProgressReadRepository
            .BuildPlanStepsQueryable(
                this.unitOfWork.GetTable<BrewPlanStepRow>(),
                ownerId,
                brewPlanId,
                planRevisionId
            )
            .ToListAsync(cancellationToken);

        return items.ToDictionary(s => s.PlanStepId);
    }

    private sealed record PlannedCascadeUpdate(
        BrewSessionStepRow Row,
        DateTimeOffset? EstimatedStartAt,
        DateTimeOffset? EstimatedEndAt
    );

    private sealed record PlannedStepChanges(
        HashSet<Guid> ModifiedStepIds,
        List<PlannedCascadeUpdate> CascadeUpdates,
        DateTimeOffset? StartEstimatedEndAt
    );

    private static PlannedStepChanges BuildPlannedStepChanges(
        List<BrewSessionStepRow> stepRows,
        BrewSessionStepRow? completeStep,
        BrewSessionStepRow? startStep,
        IReadOnlyDictionary<
            Guid,
            BrewSessionProgressReadRepository.PlanStepTargetProjection
        > planStepMap,
        DateTimeOffset effectiveOccurredAt
    )
    {
        var nodes = new BrewSessionStepScheduler.StepScheduleNode[stepRows.Count];
        var modifiedStepIds = new HashSet<Guid>();
        DateTimeOffset? startEstimatedEndAt = null;

        for (var i = 0; i < stepRows.Count; i++)
        {
            var row = stepRows[i];
            BrewSessionProgressReadRepository.PlanStepTargetProjection? target = null;
            if (row.PlanStepId.HasValue)
            {
                planStepMap.TryGetValue(row.PlanStepId.Value, out target);
            }

            var status = row.Status;
            var estimatedStartAt = row.EstimatedStartAt;
            var estimatedEndAt = row.EstimatedEndAt;
            var actualStartAt = row.ActualStartAt;
            var actualEndAt = row.ActualEndAt;

            if (completeStep is not null && row.Id == completeStep.Id)
            {
                actualStartAt ??= effectiveOccurredAt;
                actualEndAt = effectiveOccurredAt;
                estimatedStartAt ??= actualStartAt;
                status = stepStatusCompleted;
                modifiedStepIds.Add(row.Id);
            }

            if (startStep is not null && row.Id == startStep.Id)
            {
                actualStartAt = effectiveOccurredAt;
                status = stepStatusActive;
                estimatedStartAt ??= effectiveOccurredAt;
                estimatedEndAt =
                    target is not null && target.DurationSeconds.HasValue
                        ? BrewSessionStepScheduler.AddSecondsOrNull(
                            effectiveOccurredAt,
                            target.DurationSeconds.Value
                        )
                        : null;
                startEstimatedEndAt = estimatedEndAt;
                modifiedStepIds.Add(row.Id);
            }

            nodes[i] = new BrewSessionStepScheduler.StepScheduleNode(
                row.Id,
                row.ParentStepId,
                row.Position,
                status,
                target?.DurationSeconds,
                target?.RelativeOffsetSeconds,
                estimatedStartAt,
                estimatedEndAt,
                actualStartAt,
                actualEndAt
            );
        }

        var estimates = BrewSessionStepScheduler.RecalculateDependentEstimates(nodes);
        var byId = estimates.ToDictionary(e => e.StepId);
        var cascadeUpdates = new List<PlannedCascadeUpdate>();

        for (var i = 0; i < stepRows.Count; i++)
        {
            var row = stepRows[i];
            if (
                string.Equals(nodes[i].Status, stepStatusPending, StringComparison.Ordinal)
                && byId.TryGetValue(row.Id, out var est)
                && (
                    row.EstimatedStartAt != est.EstimatedStartAt
                    || row.EstimatedEndAt != est.EstimatedEndAt
                )
            )
            {
                cascadeUpdates.Add(
                    new PlannedCascadeUpdate(row, est.EstimatedStartAt, est.EstimatedEndAt)
                );
                modifiedStepIds.Add(row.Id);
            }
        }

        return new PlannedStepChanges(modifiedStepIds, cascadeUpdates, startEstimatedEndAt);
    }

    private long AdvanceSessionRowVersion(BrewSessionRow row, long expectedVersion)
    {
        this
            .dbContext.Entry(row)
            .Property(nameof(BrewSessionRow.ConcurrencyVersion))
            .OriginalValue = expectedVersion;
        var next = expectedVersion + 1;
        row.ConcurrencyVersion = next;
        return next;
    }

    private long AdvancePlanRowVersion(BrewPlanRow row)
    {
        var original = row.ConcurrencyVersion;
        this.dbContext.Entry(row).Property(nameof(BrewPlanRow.ConcurrencyVersion)).OriginalValue =
            original;
        var next = original + 1;
        row.ConcurrencyVersion = next;
        return next;
    }

    private void AdvanceStepRowVersion(BrewSessionStepRow row)
    {
        var original = row.ConcurrencyVersion;
        this
            .dbContext.Entry(row)
            .Property(nameof(BrewSessionStepRow.ConcurrencyVersion))
            .OriginalValue = original;
        row.ConcurrencyVersion = original + 1;
    }

    private long AdvanceEquipmentUseRowVersion(BrewEquipmentUseRow row)
    {
        var original = row.ConcurrencyVersion;
        this
            .dbContext.Entry(row)
            .Property(nameof(BrewEquipmentUseRow.ConcurrencyVersion))
            .OriginalValue = original;
        var next = original + 1;
        row.ConcurrencyVersion = next;
        return next;
    }

    private long AdvanceReservationRowVersion(InventoryReservationRow row)
    {
        var original = row.ConcurrencyVersion;
        this
            .dbContext.Entry(row)
            .Property(nameof(InventoryReservationRow.ConcurrencyVersion))
            .OriginalValue = original;
        var next = original + 1;
        row.ConcurrencyVersion = next;
        return next;
    }

    private static DomainAuditRow CreateAuditRow(
        Guid ownerId,
        Guid operationId,
        Guid sessionId,
        string action,
        JsonDocument details,
        DateTimeOffset now
    ) =>
        new()
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            OperationId = operationId,
            EntityKind = auditEntityKind,
            EntityId = sessionId,
            Action = action,
            Details = details,
            CreatedAt = now,
        };

    private static BrewSessionActualStep ToActualStep(BrewSessionStepRow step) =>
        new(
            step.Id,
            step.PlanStepId,
            step.ParentStepId,
            step.Kind,
            step.NameSnapshot,
            step.Position,
            step.Status,
            step.EstimatedStartAt,
            step.EstimatedEndAt,
            step.ActualStartAt,
            step.ActualEndAt,
            step.ConfirmedAt,
            step.Notes
        );

    private static BrewSessionEquipmentUseSummary ToEquipmentUseSummary(
        BrewEquipmentUseRow use,
        EquipmentRow? equipment
    ) =>
        new(
            use.Id,
            use.EquipmentId,
            use.PlanEquipmentId,
            use.Role,
            use.NameSnapshot,
            equipment?.Kind,
            equipment?.OperationalStatus,
            use.CapacityMl,
            use.Watts,
            use.StartedAt,
            use.EndedAt,
            use.EndEventId,
            use.ConcurrencyVersion
        );

    private static BrewSessionEventSummary ToEventSummary(BrewEventRow ev) =>
        new(ev.Id, ev.OperationId, ev.Kind, ev.OccurredAt, ev.Description, ev.StepId, ev.CreatedAt);

    private static string BuildStageDescription(
        string previousStatus,
        string targetStatus,
        string? stageKind,
        string? stageName
    )
    {
        var label = stageName ?? stageKind;
        if (string.Equals(previousStatus, targetStatus, StringComparison.Ordinal))
        {
            return $"Recorded {targetStatus} stage '{label}'.";
        }

        return label is null
            ? $"Transitioned session from {previousStatus} to {targetStatus}."
            : $"Transitioned session from {previousStatus} to {targetStatus} ({label}).";
    }

    private static string BuildTransferDescription(
        string transferKind,
        string? sourceName,
        string? targetName
    ) =>
        transferKind switch
        {
            "Fill" => $"Filled '{targetName}'.",
            "Release" => $"Released '{sourceName}'.",
            _ => $"{transferKind} from '{sourceName}' to '{targetName}'.",
        };

    private static JsonDocument? BuildStageEventMetadata(
        PreparedTransitionBrewSessionStage command,
        Guid? filledUseId
    )
    {
        if (
            command.StageKind is null
            && command.StageName is null
            && !command.TargetTemperatureMinC.HasValue
            && !command.TargetTemperatureMaxC.HasValue
            && !filledUseId.HasValue
            && command.Notes is null
        )
        {
            return null;
        }

        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteString("targetStatus", command.TargetStatus);
            if (command.StageKind is not null)
            {
                writer.WriteString("stageKind", command.StageKind);
            }

            if (command.StageName is not null)
            {
                writer.WriteString("stageName", command.StageName);
            }

            if (command.TargetTemperatureMinC.HasValue)
            {
                writer.WriteNumber("targetTemperatureMinC", command.TargetTemperatureMinC.Value);
            }

            if (command.TargetTemperatureMaxC.HasValue)
            {
                writer.WriteNumber("targetTemperatureMaxC", command.TargetTemperatureMaxC.Value);
            }

            if (filledUseId.HasValue)
            {
                writer.WriteString("filledEquipmentUseId", filledUseId.Value);
            }

            if (command.Notes is not null)
            {
                writer.WriteString("notes", command.Notes);
            }

            writer.WriteEndObject();
        }

        return JsonDocument.Parse(stream.ToArray());
    }

    private static JsonDocument BuildTransferEventMetadata(
        PreparedRecordBrewEquipmentTransfer command,
        Guid? sourceUseId,
        Guid? targetUseId
    )
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteString("transferKind", command.TransferKind);
            if (sourceUseId.HasValue)
            {
                writer.WriteString("sourceEquipmentUseId", sourceUseId.Value);
            }

            if (targetUseId.HasValue)
            {
                writer.WriteString("startedEquipmentUseId", targetUseId.Value);
            }

            if (command.TransferredVolumeMl.HasValue)
            {
                writer.WriteNumber("transferredVolumeMl", command.TransferredVolumeMl.Value);
            }

            if (command.Notes is not null)
            {
                writer.WriteString("notes", command.Notes);
            }

            writer.WriteEndObject();
        }

        return JsonDocument.Parse(stream.ToArray());
    }
}
