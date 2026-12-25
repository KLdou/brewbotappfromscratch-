using System.Globalization;
using System.Text.Json;
using BrewBotApp.Application.BrewPlans;
using BrewBotApp.Application.BrewPlans.Models.Queries;
using BrewBotApp.Application.BrewPlans.Models.Results;
using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.BrewSessions.Models.Commands;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Persistence;
using BrewBotApp.BrewingCalculations.Volumes;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed partial class BrewSessionWriteRepository : IBrewSessionWriteRepository
{
    public async Task<CommandResult<BrewSessionStepTransitionResult>> StartStepAsync(
        Guid ownerId,
        PreparedStartBrewSessionStep command,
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

        var (context, earlyResult) = await this.TryBeginStepCommandAsync(
            ownerId,
            command.IdempotencyKey,
            startStepOperationKind,
            command.RequestHash,
            command.ExpectedSessionConcurrencyVersion,
            command.ExpectedStepConcurrencyVersion,
            command.BrewSessionId,
            command.StepId,
            startStepAuditAction,
            requireActiveSession: true,
            transaction,
            cancellationToken
        );
        if (earlyResult is not null)
        {
            return earlyResult;
        }

        var sessionRow = context!.Session;
        var stepRows = context.Steps;
        var targetStep = context.Target;

        if (!string.Equals(targetStep.Status, stepStatusPending, StringComparison.Ordinal))
        {
            return await RollbackCleanAndFailAsync<BrewSessionStepTransitionResult>(
                transaction,
                new CommandError(CommandFailureKind.Conflict, "Status"),
                cancellationToken
            );
        }

        var planStepMap = await this.LoadPlanStepTargetMapAsync(
            ownerId,
            sessionRow.BrewPlanId,
            sessionRow.PlanRevisionId,
            cancellationToken
        );

        var now = InventoryAuditJson.TruncateToUtcMicroseconds(this.timeProvider.GetUtcNow());
        var actualStart = command.OccurredAt.HasValue
            ? InventoryAuditJson.TruncateToUtcMicroseconds(command.OccurredAt.Value)
            : now;
        var operationId = Guid.NewGuid();

        targetStep.Status = stepStatusActive;
        targetStep.ActualStartAt = actualStart;
        ApplyStepActivatedEstimates(targetStep, actualStart, planStepMap);
        targetStep.ConfirmedAt = now;
        if (command.Notes is not null)
        {
            targetStep.Notes = command.Notes;
        }

        targetStep.UpdatedAt = now;
        var modifiedStepIds = new HashSet<Guid> { targetStep.Id };
        this.RecalculateAndApplyPendingCascade(stepRows, planStepMap, now, modifiedStepIds);

        return await this.CommitStepTransitionAsync(
            ownerId,
            operationId,
            startStepOperationKind,
            startStepAuditAction,
            command.IdempotencyKey,
            command.RequestHash,
            command.ExpectedSessionConcurrencyVersion,
            sessionRow,
            stepRows,
            planStepMap,
            modifiedStepIds,
            targetStep.Id,
            startedNextStepId: null,
            [
                new BrewEventRow
                {
                    Id = Guid.NewGuid(),
                    UserId = ownerId,
                    BrewSessionId = sessionRow.Id,
                    OperationId = operationId,
                    Kind = "StepStarted",
                    OccurredAt = actualStart,
                    Description = $"Started step '{targetStep.NameSnapshot}'.",
                    StepId = targetStep.Id,
                    CreatedAt = now,
                },
            ],
            now,
            transaction,
            cancellationToken
        );
    }

    public async Task<CommandResult<BrewSessionStepTransitionResult>> CompleteStepAsync(
        Guid ownerId,
        PreparedCompleteBrewSessionStep command,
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

        var (context, earlyResult) = await this.TryBeginStepCommandAsync(
            ownerId,
            command.IdempotencyKey,
            completeStepOperationKind,
            command.RequestHash,
            command.ExpectedSessionConcurrencyVersion,
            command.ExpectedStepConcurrencyVersion,
            command.BrewSessionId,
            command.StepId,
            completeStepAuditAction,
            requireActiveSession: true,
            transaction,
            cancellationToken
        );
        if (earlyResult is not null)
        {
            return earlyResult;
        }

        var sessionRow = context!.Session;
        var stepRows = context.Steps;
        var targetStep = context.Target;

        var canComplete =
            string.Equals(targetStep.Status, stepStatusActive, StringComparison.Ordinal)
            || string.Equals(targetStep.Status, stepStatusPending, StringComparison.Ordinal);
        if (!canComplete)
        {
            return await RollbackCleanAndFailAsync<BrewSessionStepTransitionResult>(
                transaction,
                new CommandError(CommandFailureKind.Conflict, "Status"),
                cancellationToken
            );
        }

        var now = InventoryAuditJson.TruncateToUtcMicroseconds(this.timeProvider.GetUtcNow());
        var actualEnd = command.OccurredAt.HasValue
            ? InventoryAuditJson.TruncateToUtcMicroseconds(command.OccurredAt.Value)
            : now;
        var commandActualStart = command.ActualStartAt.HasValue
            ? InventoryAuditJson.TruncateToUtcMicroseconds(command.ActualStartAt.Value)
            : (DateTimeOffset?)null;
        var effectiveStart = targetStep.ActualStartAt ?? commandActualStart ?? actualEnd;
        if (actualEnd < effectiveStart)
        {
            var invalidField =
                !command.OccurredAt.HasValue
                && !targetStep.ActualStartAt.HasValue
                && commandActualStart.HasValue
                    ? "ActualStartAt"
                    : "OccurredAt";
            return await RollbackCleanAndFailAsync<BrewSessionStepTransitionResult>(
                transaction,
                new CommandError(CommandFailureKind.InvalidRequest, invalidField),
                cancellationToken
            );
        }

        var planStepMap = await this.LoadPlanStepTargetMapAsync(
            ownerId,
            sessionRow.BrewPlanId,
            sessionRow.PlanRevisionId,
            cancellationToken
        );

        var operationId = Guid.NewGuid();
        targetStep.Status = stepStatusCompleted;
        targetStep.ActualStartAt = effectiveStart;
        targetStep.ActualEndAt = actualEnd;
        targetStep.EstimatedStartAt ??= effectiveStart;
        targetStep.ConfirmedAt = now;
        if (command.Notes is not null)
        {
            targetStep.Notes = command.Notes;
        }

        targetStep.UpdatedAt = now;
        var modifiedStepIds = new HashSet<Guid> { targetStep.Id };
        this.RecalculateAndApplyPendingCascade(stepRows, planStepMap, now, modifiedStepIds);

        return await this.CommitStepTransitionAsync(
            ownerId,
            operationId,
            completeStepOperationKind,
            completeStepAuditAction,
            command.IdempotencyKey,
            command.RequestHash,
            command.ExpectedSessionConcurrencyVersion,
            sessionRow,
            stepRows,
            planStepMap,
            modifiedStepIds,
            targetStep.Id,
            startedNextStepId: null,
            [
                new BrewEventRow
                {
                    Id = Guid.NewGuid(),
                    UserId = ownerId,
                    BrewSessionId = sessionRow.Id,
                    OperationId = operationId,
                    Kind = "StepCompleted",
                    OccurredAt = actualEnd,
                    Description = $"Completed step '{targetStep.NameSnapshot}'.",
                    StepId = targetStep.Id,
                    CreatedAt = now,
                },
            ],
            now,
            transaction,
            cancellationToken
        );
    }

    public async Task<CommandResult<BrewSessionStepTransitionResult>> ReportTemperatureReachedAsync(
        Guid ownerId,
        PreparedReportBrewTemperatureReached command,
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

        var (context, earlyResult) = await this.TryBeginStepCommandAsync(
            ownerId,
            command.IdempotencyKey,
            tempReachedOperationKind,
            command.RequestHash,
            command.ExpectedSessionConcurrencyVersion,
            command.ExpectedStepConcurrencyVersion,
            command.BrewSessionId,
            command.StepId,
            tempReachedAuditAction,
            requireActiveSession: true,
            transaction,
            cancellationToken
        );
        if (earlyResult is not null)
        {
            return earlyResult;
        }

        var sessionRow = context!.Session;
        var stepRows = context.Steps;
        var targetStep = context.Target;

        var canReach =
            string.Equals(targetStep.Status, stepStatusActive, StringComparison.Ordinal)
            || string.Equals(targetStep.Status, stepStatusPending, StringComparison.Ordinal);
        if (!canReach)
        {
            return await RollbackCleanAndFailAsync<BrewSessionStepTransitionResult>(
                transaction,
                new CommandError(CommandFailureKind.Conflict, "Status"),
                cancellationToken
            );
        }

        var now = InventoryAuditJson.TruncateToUtcMicroseconds(this.timeProvider.GetUtcNow());
        var reachedAt = command.ReachedAt.HasValue
            ? InventoryAuditJson.TruncateToUtcMicroseconds(command.ReachedAt.Value)
            : now;
        if (targetStep.ActualStartAt.HasValue && reachedAt < targetStep.ActualStartAt.Value)
        {
            return await RollbackCleanAndFailAsync<BrewSessionStepTransitionResult>(
                transaction,
                new CommandError(CommandFailureKind.InvalidRequest, "ReachedAt"),
                cancellationToken
            );
        }

        var planStepMap = await this.LoadPlanStepTargetMapAsync(
            ownerId,
            sessionRow.BrewPlanId,
            sessionRow.PlanRevisionId,
            cancellationToken
        );

        var operationId = Guid.NewGuid();
        targetStep.Status = stepStatusCompleted;
        targetStep.ActualStartAt ??= reachedAt;
        targetStep.ActualEndAt = reachedAt;
        targetStep.EstimatedStartAt ??= targetStep.ActualStartAt;
        targetStep.ConfirmedAt = now;
        if (command.Notes is not null)
        {
            targetStep.Notes = command.Notes;
        }

        targetStep.UpdatedAt = now;
        var modifiedStepIds = new HashSet<Guid> { targetStep.Id };

        var tempDesc = command.ReportedTemperatureC.HasValue
            ? $"Target temperature {FormatCanonicalDecimal(command.ReportedTemperatureC.Value)}°C reached on step '{targetStep.NameSnapshot}'."
            : $"Target temperature reached on step '{targetStep.NameSnapshot}'.";

        var events = new List<BrewEventRow>
        {
            new()
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewSessionId = sessionRow.Id,
                OperationId = operationId,
                Kind = "TemperatureReached",
                OccurredAt = reachedAt,
                Description = tempDesc,
                StepId = targetStep.Id,
                Metadata = CreateTemperatureMetadata(command.ReportedTemperatureC),
                CreatedAt = now,
            },
        };

        Guid? startedNextStepId = null;
        if (command.AutoStartNextStep)
        {
            var nextSibling = stepRows.FirstOrDefault(s =>
                s.ParentStepId == targetStep.ParentStepId
                && string.Equals(s.Status, stepStatusPending, StringComparison.Ordinal)
                && (
                    s.Position > targetStep.Position
                    || (s.Position == targetStep.Position && s.Id.CompareTo(targetStep.Id) > 0)
                )
            );
            if (nextSibling is not null)
            {
                nextSibling.Status = stepStatusActive;
                nextSibling.ActualStartAt = reachedAt;
                ApplyStepActivatedEstimates(nextSibling, reachedAt, planStepMap);
                nextSibling.ConfirmedAt = now;
                nextSibling.UpdatedAt = now;
                modifiedStepIds.Add(nextSibling.Id);
                startedNextStepId = nextSibling.Id;

                events.Add(
                    new BrewEventRow
                    {
                        Id = Guid.NewGuid(),
                        UserId = ownerId,
                        BrewSessionId = sessionRow.Id,
                        OperationId = operationId,
                        Kind = "StepStarted",
                        OccurredAt = reachedAt,
                        Description =
                            $"Started next step '{nextSibling.NameSnapshot}' at temperature reach.",
                        StepId = nextSibling.Id,
                        CreatedAt = now,
                    }
                );
            }
        }

        this.RecalculateAndApplyPendingCascade(stepRows, planStepMap, now, modifiedStepIds);

        return await this.CommitStepTransitionAsync(
            ownerId,
            operationId,
            tempReachedOperationKind,
            tempReachedAuditAction,
            command.IdempotencyKey,
            command.RequestHash,
            command.ExpectedSessionConcurrencyVersion,
            sessionRow,
            stepRows,
            planStepMap,
            modifiedStepIds,
            targetStep.Id,
            startedNextStepId,
            events,
            now,
            transaction,
            cancellationToken
        );
    }

    public async Task<CommandResult<BrewSessionStepTransitionResult>> CorrectStepTimingAsync(
        Guid ownerId,
        PreparedCorrectBrewSessionStepTiming command,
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

        var (context, earlyResult) = await this.TryBeginStepCommandAsync(
            ownerId,
            command.IdempotencyKey,
            correctTimingOperationKind,
            command.RequestHash,
            command.ExpectedSessionConcurrencyVersion,
            command.ExpectedStepConcurrencyVersion,
            command.BrewSessionId,
            command.StepId,
            correctTimingAuditAction,
            requireActiveSession: false,
            transaction,
            cancellationToken
        );
        if (earlyResult is not null)
        {
            return earlyResult;
        }

        var sessionRow = context!.Session;
        var stepRows = context.Steps;
        var targetStep = context.Target;

        var isActiveStep = string.Equals(
            targetStep.Status,
            stepStatusActive,
            StringComparison.Ordinal
        );
        var isCompletedStep = string.Equals(
            targetStep.Status,
            stepStatusCompleted,
            StringComparison.Ordinal
        );
        if (!isActiveStep && !isCompletedStep)
        {
            return await RollbackCleanAndFailAsync<BrewSessionStepTransitionResult>(
                transaction,
                new CommandError(CommandFailureKind.Conflict, "Status"),
                cancellationToken
            );
        }

        if (isActiveStep && command.ActualEndAt.IsSpecified)
        {
            return await RollbackCleanAndFailAsync<BrewSessionStepTransitionResult>(
                transaction,
                new CommandError(CommandFailureKind.Conflict, "Status"),
                cancellationToken
            );
        }

        var previousStart = targetStep.ActualStartAt;
        var previousEnd = targetStep.ActualEndAt;
        var newStart = command.ActualStartAt.IsSpecified
            ? InventoryAuditJson.TruncateToUtcMicroseconds(command.ActualStartAt.Value)
            : previousStart;
        var newEnd = command.ActualEndAt.IsSpecified
            ? InventoryAuditJson.TruncateToUtcMicroseconds(command.ActualEndAt.Value)
            : previousEnd;

        if (newStart.HasValue && newEnd.HasValue && newEnd.Value < newStart.Value)
        {
            return await RollbackCleanAndFailAsync<BrewSessionStepTransitionResult>(
                transaction,
                new CommandError(CommandFailureKind.InvalidRequest, "ActualEndAt"),
                cancellationToken
            );
        }

        var planStepMap = await this.LoadPlanStepTargetMapAsync(
            ownerId,
            sessionRow.BrewPlanId,
            sessionRow.PlanRevisionId,
            cancellationToken
        );

        var now = InventoryAuditJson.TruncateToUtcMicroseconds(this.timeProvider.GetUtcNow());
        var operationId = Guid.NewGuid();

        targetStep.ActualStartAt = newStart;
        targetStep.ActualEndAt = newEnd;
        if (
            isActiveStep
            && newStart.HasValue
            && targetStep.PlanStepId.HasValue
            && planStepMap.TryGetValue(targetStep.PlanStepId.Value, out var targetPlanStep)
            && targetPlanStep.DurationSeconds.HasValue
        )
        {
            targetStep.EstimatedEndAt = BrewSessionStepScheduler.AddSecondsOrNull(
                newStart.Value,
                targetPlanStep.DurationSeconds.Value
            );
        }

        targetStep.ConfirmedAt = now;
        targetStep.UpdatedAt = now;

        var modifiedStepIds = new HashSet<Guid> { targetStep.Id };
        if (IsActiveSessionStatus(sessionRow.Status))
        {
            this.RecalculateAndApplyPendingCascade(stepRows, planStepMap, now, modifiedStepIds);
        }

        var occurredAt = newEnd ?? newStart ?? now;
        var desc = command.Reason is not null
            ? $"Corrected timing on step '{targetStep.NameSnapshot}': {command.Reason}"
            : $"Corrected timing on step '{targetStep.NameSnapshot}'.";

        return await this.CommitStepTransitionAsync(
            ownerId,
            operationId,
            correctTimingOperationKind,
            correctTimingAuditAction,
            command.IdempotencyKey,
            command.RequestHash,
            command.ExpectedSessionConcurrencyVersion,
            sessionRow,
            stepRows,
            planStepMap,
            modifiedStepIds,
            targetStep.Id,
            startedNextStepId: null,
            [
                new BrewEventRow
                {
                    Id = Guid.NewGuid(),
                    UserId = ownerId,
                    BrewSessionId = sessionRow.Id,
                    OperationId = operationId,
                    Kind = "StepTimingCorrected",
                    OccurredAt = occurredAt,
                    Description = desc,
                    StepId = targetStep.Id,
                    Metadata = CreateTimingCorrectionMetadata(
                        previousStart,
                        previousEnd,
                        newStart,
                        newEnd,
                        command.Reason
                    ),
                    CreatedAt = now,
                },
            ],
            now,
            transaction,
            cancellationToken
        );
    }

    private async Task<CommandResult<BrewSessionStepTransitionResult>?> TryReplayStepTransitionAsync(
        Guid ownerId,
        string idempotencyKey,
        string operationKind,
        string requestHash,
        long expectedSessionConcurrencyVersion,
        Guid brewSessionId,
        Guid stepId,
        string auditAction,
        IUnitOfWorkTransaction transaction,
        CancellationToken cancellationToken
    )
    {
        await InventoryWriteLocks.AcquireIdempotencyLockAsync(
            this.dbContext,
            ownerId,
            idempotencyKey,
            cancellationToken
        );

        var existingOp = await InventoryOperationPersistence.LookupExistingOperationAsync(
            this.unitOfWork,
            ownerId,
            idempotencyKey,
            cancellationToken
        );
        if (existingOp is null)
        {
            return null;
        }

        var replayError = InventoryOperationPersistence.ValidateReplayHeader(
            existingOp,
            operationKind,
            requestHash,
            expectedSessionConcurrencyVersion
        );
        if (replayError is not null)
        {
            return await RollbackCleanAndFailAsync<BrewSessionStepTransitionResult>(
                transaction,
                replayError,
                cancellationToken
            );
        }

        var (ok, payload) =
            await this.LoadAndParseSingleAuditAsync<BrewSessionAuditSnapshots.StepTransitionAuditPayload>(
                ownerId,
                existingOp.Id,
                brewSessionId,
                auditAction,
                BrewSessionAuditSnapshots.TryParseStepTransitionAudit,
                cancellationToken
            );
        if (
            !ok
            || payload is null
            || payload.BrewSessionId != brewSessionId
            || payload.UpdatedStep.StepId != stepId
        )
        {
            return await RollbackCleanAndFailAsync<BrewSessionStepTransitionResult>(
                transaction,
                new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey"),
                cancellationToken
            );
        }

        await transaction.RollbackCleanAsync(cancellationToken);

        return CommandResult<BrewSessionStepTransitionResult>.Success(
            new BrewSessionStepTransitionResult(
                existingOp.Id,
                payload.BrewSessionId,
                payload.SessionStatus,
                payload.SessionConcurrencyVersion,
                payload.UpdatedStep,
                payload.StartedNextStep,
                payload.Steps,
                payload.Events,
                existingOp.CommittedAt!.Value,
                WasReplayed: true
            )
        );
    }

    private sealed record StepCommandContext(
        BrewSessionRow Session,
        List<BrewSessionStepRow> Steps,
        BrewSessionStepRow Target
    );

    private async Task<(
        StepCommandContext? Context,
        CommandResult<BrewSessionStepTransitionResult>? EarlyResult
    )> TryBeginStepCommandAsync(
        Guid ownerId,
        string idempotencyKey,
        string operationKind,
        string requestHash,
        long expectedSessionConcurrencyVersion,
        long? expectedStepConcurrencyVersion,
        Guid brewSessionId,
        Guid stepId,
        string auditAction,
        bool requireActiveSession,
        IUnitOfWorkTransaction transaction,
        CancellationToken cancellationToken
    )
    {
        var replayResult = await this.TryReplayStepTransitionAsync(
            ownerId,
            idempotencyKey,
            operationKind,
            requestHash,
            expectedSessionConcurrencyVersion,
            brewSessionId,
            stepId,
            auditAction,
            transaction,
            cancellationToken
        );
        if (replayResult is not null)
        {
            return (null, replayResult);
        }

        await BrewSessionWriteLocks.AcquireOwnerSessionLockAsync(
            this.dbContext,
            ownerId,
            cancellationToken
        );

        var (sessionRow, sessionErr) = await this.LoadOwnedSessionForUpdateAsync(
            ownerId,
            brewSessionId,
            expectedSessionConcurrencyVersion,
            requireActiveSession,
            "ExpectedSessionConcurrencyVersion",
            cancellationToken
        );
        if (sessionErr is not null)
        {
            return (
                null,
                await RollbackCleanAndFailAsync<BrewSessionStepTransitionResult>(
                    transaction,
                    sessionErr,
                    cancellationToken
                )
            );
        }

        var stepRows = await this.LoadStepsForUpdateAsync(
            ownerId,
            sessionRow!.Id,
            sessionRow.BrewPlanId,
            sessionRow.PlanRevisionId,
            cancellationToken
        );
        var targetStep = stepRows.SingleOrDefault(s => s.Id == stepId);
        if (targetStep is null)
        {
            return (
                null,
                await RollbackCleanAndFailAsync<BrewSessionStepTransitionResult>(
                    transaction,
                    new CommandError(CommandFailureKind.NotFound, "StepId"),
                    cancellationToken
                )
            );
        }

        if (
            targetStep.ConcurrencyVersion == long.MaxValue
            || (
                expectedStepConcurrencyVersion.HasValue
                && targetStep.ConcurrencyVersion != expectedStepConcurrencyVersion.Value
            )
        )
        {
            return (
                null,
                await RollbackCleanAndFailAsync<BrewSessionStepTransitionResult>(
                    transaction,
                    new CommandError(CommandFailureKind.Conflict, "ExpectedStepConcurrencyVersion"),
                    cancellationToken
                )
            );
        }

        return (new StepCommandContext(sessionRow, stepRows, targetStep), null);
    }

    private static void ApplyStepActivatedEstimates(
        BrewSessionStepRow step,
        DateTimeOffset actualStart,
        IReadOnlyDictionary<
            Guid,
            BrewSessionProgressReadRepository.PlanStepTargetProjection
        > planStepMap
    )
    {
        step.EstimatedStartAt ??= actualStart;
        if (
            step.PlanStepId.HasValue
            && planStepMap.TryGetValue(step.PlanStepId.Value, out var planStep)
            && planStep.DurationSeconds.HasValue
        )
        {
            step.EstimatedEndAt = BrewSessionStepScheduler.AddSecondsOrNull(
                actualStart,
                planStep.DurationSeconds.Value
            );
        }
        else
        {
            step.EstimatedEndAt = null;
        }
    }

    private async Task<CommandResult<BrewSessionStepTransitionResult>> CommitStepTransitionAsync(
        Guid ownerId,
        Guid operationId,
        string operationKind,
        string auditAction,
        string idempotencyKey,
        string requestHash,
        long expectedSessionConcurrencyVersion,
        BrewSessionRow sessionRow,
        List<BrewSessionStepRow> stepRows,
        IReadOnlyDictionary<
            Guid,
            BrewSessionProgressReadRepository.PlanStepTargetProjection
        > planStepMap,
        HashSet<Guid> modifiedStepIds,
        Guid updatedStepId,
        Guid? startedNextStepId,
        IReadOnlyList<BrewEventRow> events,
        DateTimeOffset now,
        IUnitOfWorkTransaction transaction,
        CancellationToken cancellationToken
    )
    {
        try
        {
            var overflowingStep = stepRows.FirstOrDefault(s =>
                modifiedStepIds.Contains(s.Id) && s.ConcurrencyVersion == long.MaxValue
            );
            if (overflowingStep is not null)
            {
                var conflictField =
                    overflowingStep.Id == updatedStepId
                        ? "ExpectedStepConcurrencyVersion"
                        : "ExpectedSessionConcurrencyVersion";
                return CommandResult<BrewSessionStepTransitionResult>.Failure(
                    new CommandError(CommandFailureKind.Conflict, conflictField)
                );
            }

            sessionRow.UpdatedAt = now;
            var nextSessionVersion = this.AdvanceSessionRowVersion(
                sessionRow,
                expectedSessionConcurrencyVersion
            );

            var nextStepVersions = new Dictionary<Guid, long>(modifiedStepIds.Count);
            foreach (var step in stepRows)
            {
                if (modifiedStepIds.Contains(step.Id))
                {
                    nextStepVersions[step.Id] = this.AdvanceStepRowVersion(step);
                }
            }

            var opRow = InventoryOperationPersistence.CreateOperationRow(
                operationId,
                ownerId,
                operationKind,
                idempotencyKey,
                requestHash,
                now
            );
            opRow.TargetPlanId = sessionRow.BrewPlanId;
            opRow.TargetSessionId = sessionRow.Id;
            this.unitOfWork.Add(opRow);

            foreach (var ev in events)
            {
                this.unitOfWork.Add(ev);
            }

            var stepProjections = stepRows
                .Select(s => new BrewSessionProgressReadRepository.SessionStepProjection
                {
                    StepId = s.Id,
                    PlanStepId = s.PlanStepId,
                    ParentStepId = s.ParentStepId,
                    Kind = s.Kind,
                    NameSnapshot = s.NameSnapshot,
                    Position = s.Position,
                    Status = s.Status,
                    ConcurrencyVersion = nextStepVersions.TryGetValue(s.Id, out var nv)
                        ? nv
                        : s.ConcurrencyVersion,
                    EstimatedStartAt = s.EstimatedStartAt,
                    EstimatedEndAt = s.EstimatedEndAt,
                    ActualStartAt = s.ActualStartAt,
                    ActualEndAt = s.ActualEndAt,
                    ConfirmedAt = s.ConfirmedAt,
                    Notes = s.Notes,
                })
                .ToList();

            var progressItems = BrewSessionProgressReadRepository.BuildProgressItems(
                now,
                stepProjections,
                planStepMap,
                IsActiveSessionStatus(sessionRow.Status)
            );
            var updatedItem = progressItems.Single(i => i.StepId == updatedStepId);
            var nextItem = startedNextStepId.HasValue
                ? progressItems.Single(i => i.StepId == startedNextStepId.Value)
                : null;
            var eventSummaries = events
                .Select(e => new BrewSessionEventSummary(
                    e.Id,
                    e.OperationId,
                    e.Kind,
                    e.OccurredAt,
                    e.Description,
                    e.StepId,
                    e.CreatedAt
                ))
                .ToList();

            using var auditDoc = BrewSessionAuditSnapshots.CreateStepTransitionAudit(
                sessionRow.Id,
                sessionRow.Status,
                nextSessionVersion,
                updatedItem,
                nextItem,
                progressItems,
                eventSummaries
            );
            var auditRow = CreateAuditRow(
                ownerId,
                operationId,
                sessionRow.Id,
                auditAction,
                auditDoc,
                now
            );
            this.unitOfWork.Add(auditRow);

            var affectsSelectedBoilStep =
                sessionRow.BoilStepId.HasValue
                && (
                    sessionRow.BoilStepId.Value == updatedStepId
                    || (
                        startedNextStepId.HasValue
                        && sessionRow.BoilStepId.Value == startedNextStepId.Value
                    )
                );

            if (!affectsSelectedBoilStep)
            {
                var saveErr = await this.CommitWithExceptionMappingAsync(
                    transaction,
                    "ExpectedSessionConcurrencyVersion",
                    cancellationToken
                );
                if (saveErr is not null)
                {
                    return CommandResult<BrewSessionStepTransitionResult>.Failure(saveErr);
                }
            }
            else
            {
                var saveErr = await this.SaveWithExceptionMappingAsync(
                    "ExpectedSessionConcurrencyVersion",
                    cancellationToken
                );
                if (saveErr is not null)
                {
                    return CommandResult<BrewSessionStepTransitionResult>.Failure(saveErr);
                }

                var recalcResult =
                    await this.actualResultAutoRecalculator.ApplyAfterDomainFlushAsync(
                        sessionRow,
                        new BrewActualResultWriteContext(
                            ownerId,
                            sessionRow.Id,
                            nextSessionVersion,
                            now
                        ),
                        cancellationToken
                    );
                if (!recalcResult.IsSuccess)
                {
                    this.DetachIfTracked(auditRow);
                    foreach (var ev in events)
                    {
                        this.DetachIfTracked(ev);
                    }

                    return CommandResult<BrewSessionStepTransitionResult>.Failure(
                        recalcResult.Error
                            ?? new CommandError(CommandFailureKind.InvalidData, "Calculation")
                    );
                }

                var commitErr = await this.CommitWithExceptionMappingAsync(
                    transaction,
                    "ExpectedSessionConcurrencyVersion",
                    cancellationToken
                );
                if (commitErr is not null)
                {
                    return CommandResult<BrewSessionStepTransitionResult>.Failure(commitErr);
                }
            }

            this.DetachIfTracked(auditRow);
            foreach (var ev in events)
            {
                this.DetachIfTracked(ev);
            }

            return CommandResult<BrewSessionStepTransitionResult>.Success(
                new BrewSessionStepTransitionResult(
                    operationId,
                    sessionRow.Id,
                    sessionRow.Status,
                    nextSessionVersion,
                    updatedItem,
                    nextItem,
                    progressItems,
                    eventSummaries,
                    now,
                    WasReplayed: false
                )
            );
        }
        finally
        {
            foreach (var ev in events)
            {
                ev.Metadata?.Dispose();
            }
        }
    }

    private void RecalculateAndApplyPendingCascade(
        List<BrewSessionStepRow> stepRows,
        IReadOnlyDictionary<
            Guid,
            BrewSessionProgressReadRepository.PlanStepTargetProjection
        > planStepMap,
        DateTimeOffset now,
        HashSet<Guid> modifiedStepIds
    )
    {
        var nodes = stepRows
            .Select(s =>
            {
                BrewSessionProgressReadRepository.PlanStepTargetProjection? target = null;
                if (s.PlanStepId.HasValue)
                {
                    planStepMap.TryGetValue(s.PlanStepId.Value, out target);
                }

                return new BrewSessionStepScheduler.StepScheduleNode(
                    s.Id,
                    s.ParentStepId,
                    s.Position,
                    s.Status,
                    target?.DurationSeconds,
                    target?.RelativeOffsetSeconds,
                    s.EstimatedStartAt,
                    s.EstimatedEndAt,
                    s.ActualStartAt,
                    s.ActualEndAt
                );
            })
            .ToList();

        var recalculated = BrewSessionStepScheduler
            .RecalculateDependentEstimates(nodes)
            .ToDictionary(e => e.StepId);

        foreach (var step in stepRows)
        {
            if (!string.Equals(step.Status, stepStatusPending, StringComparison.Ordinal))
            {
                continue;
            }

            if (!recalculated.TryGetValue(step.Id, out var est))
            {
                continue;
            }

            if (
                step.EstimatedStartAt != est.EstimatedStartAt
                || step.EstimatedEndAt != est.EstimatedEndAt
            )
            {
                step.EstimatedStartAt = est.EstimatedStartAt;
                step.EstimatedEndAt = est.EstimatedEndAt;
                step.UpdatedAt = now;
                modifiedStepIds.Add(step.Id);
            }
        }
    }
}
