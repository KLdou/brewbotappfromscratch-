using System.Text.Json;
using BrewBotApp.Application.BrewSessions.Models.Commands;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed partial class BrewSessionPostBrewWriteRepository
{
    private const string reservationStatusActive = "Active";
    private const string reservationStatusFulfilled = "Fulfilled";
    private const string reservationStatusReleased = "Released";
    private const string reservationStatusCancelled = "Cancelled";

    public async Task<CommandResult<CompleteBrewSessionResult>> CompleteSessionAsync(
        Guid ownerId,
        PreparedCompleteBrewSession command,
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

        // Lock order: Idempotency -> OwnerStock -> OwnerPlan -> OwnerSession
        var (replayDoc, replayOp, earlyError) = await this.TryBeginOperationAsync(
            ownerId,
            command.BrewSessionId,
            command.IdempotencyKey,
            completeOperationKind,
            command.RequestHash,
            command.ExpectedSessionConcurrencyVersion,
            completeAuditAction,
            acquireStockLock: true,
            acquirePlanLock: true,
            acquireSessionLock: true,
            transaction,
            cancellationToken
        );
        if (earlyError is not null)
        {
            return CommandResult<CompleteBrewSessionResult>.Failure(earlyError);
        }

        if (replayDoc is not null && replayOp is not null)
        {
            using (replayDoc)
            {
                if (
                    !BrewSessionPostBrewAuditSnapshots.TryParseCompleteSessionAudit(
                        replayDoc,
                        replayOp.Id,
                        replayOp.CommittedAt!.Value,
                        out var replayResult
                    )
                    || replayResult is null
                    || !IsValidCompleteReplay(
                        replayResult,
                        command,
                        replayOp.Id,
                        replayOp.TargetPlanId,
                        replayOp.CommittedAt!.Value
                    )
                )
                {
                    await transaction.RollbackCleanAsync(cancellationToken);
                    return CommandResult<CompleteBrewSessionResult>.Failure(
                        new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey")
                    );
                }

                await transaction.RollbackCleanAsync(cancellationToken);
                return CommandResult<CompleteBrewSessionResult>.Success(replayResult);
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
            return await RollbackCleanAndFailAsync<CompleteBrewSessionResult>(
                transaction,
                sessionErr,
                cancellationToken
            );
        }

        var now = InventoryAuditJson.TruncateToUtcMicroseconds(this.timeProvider.GetUtcNow());
        var effectiveCompletedAt = command.CompletedAt ?? now;
        if (effectiveCompletedAt < session!.StartedAt)
        {
            return await RollbackCleanAndFailAsync<CompleteBrewSessionResult>(
                transaction,
                new CommandError(CommandFailureKind.InvalidRequest, "CompletedAt"),
                cancellationToken
            );
        }

        var planRow = await this
            .unitOfWork.GetTable<BrewPlanRow>()
            .SingleOrDefaultAsync(
                p => p.UserId == ownerId && p.Id == session.BrewPlanId,
                cancellationToken
            );
        if (planRow is null)
        {
            return await RollbackCleanAndFailAsync<CompleteBrewSessionResult>(
                transaction,
                new CommandError(CommandFailureKind.InvalidData, "BrewPlanId"),
                cancellationToken
            );
        }

        if (planRow.ConcurrencyVersion == long.MaxValue)
        {
            return await RollbackCleanAndFailAsync<CompleteBrewSessionResult>(
                transaction,
                new CommandError(CommandFailureKind.Conflict, "ExpectedSessionConcurrencyVersion"),
                cancellationToken
            );
        }

        var openUses = await this
            .unitOfWork.GetTable<BrewEquipmentUseRow>()
            .Where(u => u.UserId == ownerId && u.BrewSessionId == session.Id && u.EndedAt == null)
            .OrderBy(u => u.StartedAt)
            .ThenBy(u => u.Id)
            .ToListAsync(cancellationToken);

        var openUseMap = openUses.ToDictionary(u => u.Id);
        var usesToRelease = new List<BrewEquipmentUseRow>(command.ReleaseEquipmentUseIds.Count);
        foreach (var releaseId in command.ReleaseEquipmentUseIds)
        {
            if (!openUseMap.TryGetValue(releaseId, out var openUse))
            {
                var existsOnSession = await this
                    .unitOfWork.GetTable<BrewEquipmentUseRow>()
                    .AsNoTracking()
                    .AnyAsync(
                        u =>
                            u.UserId == ownerId
                            && u.BrewSessionId == session.Id
                            && u.Id == releaseId,
                        cancellationToken
                    );
                return await RollbackCleanAndFailAsync<CompleteBrewSessionResult>(
                    transaction,
                    new CommandError(
                        existsOnSession ? CommandFailureKind.Conflict : CommandFailureKind.NotFound,
                        "ReleaseEquipmentUseIds"
                    ),
                    cancellationToken
                );
            }

            if (openUse.ConcurrencyVersion == long.MaxValue)
            {
                return await RollbackCleanAndFailAsync<CompleteBrewSessionResult>(
                    transaction,
                    new CommandError(CommandFailureKind.Conflict, "ReleaseEquipmentUseIds"),
                    cancellationToken
                );
            }

            if (effectiveCompletedAt < openUse.StartedAt)
            {
                return await RollbackCleanAndFailAsync<CompleteBrewSessionResult>(
                    transaction,
                    new CommandError(CommandFailureKind.InvalidRequest, "CompletedAt"),
                    cancellationToken
                );
            }

            usesToRelease.Add(openUse);
        }

        var openEqIds = openUses.Select(u => u.EquipmentId).Distinct().ToArray();
        var equipmentMap =
            openEqIds.Length == 0
                ? new Dictionary<Guid, EquipmentRow>()
                : await this
                    .unitOfWork.GetTable<EquipmentRow>()
                    .AsNoTracking()
                    .Where(e => e.UserId == ownerId && openEqIds.Contains(e.Id))
                    .ToDictionaryAsync(e => e.Id, cancellationToken);

        var activeReservations = await this
            .unitOfWork.GetTable<InventoryReservationRow>()
            .Where(r =>
                r.UserId == ownerId
                && r.BrewPlanId == session.BrewPlanId
                && r.Status == reservationStatusActive
            )
            .OrderBy(r => r.CreatedAt)
            .ThenBy(r => r.Id)
            .ToListAsync(cancellationToken);

        foreach (var res in activeReservations)
        {
            if (res.ConcurrencyVersion == long.MaxValue)
            {
                return await RollbackCleanAndFailAsync<CompleteBrewSessionResult>(
                    transaction,
                    new CommandError(
                        CommandFailureKind.Conflict,
                        "ExpectedSessionConcurrencyVersion"
                    ),
                    cancellationToken
                );
            }
        }

        var selectionRoles = await this
            .unitOfWork.GetTable<BrewMeasurementSelectionRow>()
            .AsNoTracking()
            .Where(m => m.UserId == ownerId && m.BrewSessionId == session.Id)
            .Select(m => m.Role)
            .ToListAsync(cancellationToken);

        var hasFgSelection = selectionRoles.Any(r =>
            string.Equals(r, "FG", StringComparison.Ordinal)
        );
        var hasPackagedVolumeSelection = selectionRoles.Any(r =>
            string.Equals(r, "PackagedVolume", StringComparison.Ordinal)
        );
        var hasPackagingEntries = await this
            .unitOfWork.GetTable<PackagingEntryRow>()
            .AsNoTracking()
            .AnyAsync(p => p.UserId == ownerId && p.BrewSessionId == session.Id, cancellationToken);
        var hasUnfinishedSteps = await this
            .unitOfWork.GetTable<BrewSessionStepRow>()
            .AsNoTracking()
            .AnyAsync(
                s =>
                    s.UserId == ownerId
                    && s.BrewSessionId == session.Id
                    && (s.Status == stepStatusPending || s.Status == stepStatusActive),
                cancellationToken
            );

        var releaseIdSet = command.ReleaseEquipmentUseIds.ToHashSet();
        var remainingOpenUses = openUses.Where(u => !releaseIdSet.Contains(u.Id)).ToList();

        var warnings = new List<BrewSessionPostBrewWarning>();
        if (!hasFgSelection)
        {
            warnings.Add(
                new BrewSessionPostBrewWarning(
                    "MissingFinalGravity",
                    "Session completed without an FG measurement; dependent ABV remains uncalculated until FG is recorded."
                )
            );
        }

        if (!hasPackagedVolumeSelection && !hasPackagingEntries)
        {
            warnings.Add(
                new BrewSessionPostBrewWarning(
                    "MissingPackagedVolume",
                    "Session completed without a packaged volume measurement or packaging entries."
                )
            );
        }

        if (hasUnfinishedSteps)
        {
            warnings.Add(
                new BrewSessionPostBrewWarning(
                    "UnfinishedStepsRemain",
                    "Session completed while some workflow steps remain Pending or Active."
                )
            );
        }

        foreach (var remaining in remainingOpenUses)
        {
            warnings.Add(
                new BrewSessionPostBrewWarning(
                    "OccupiedEquipmentRemains",
                    $"Equipment '{remaining.NameSnapshot}' remains occupied after session completion until explicitly released.",
                    EquipmentId: remaining.EquipmentId,
                    EquipmentUseId: remaining.Id
                )
            );
        }

        var previousStatus = session.Status;
        session.Status = statusCompleted;
        session.CompletedAt = effectiveCompletedAt;
        session.UpdatedAt = now;
        var nextSessionVersion = this.AdvanceSessionRowVersion(
            session,
            command.ExpectedSessionConcurrencyVersion
        );

        planRow.Status = statusCompleted;
        planRow.UpdatedAt = now;
        var nextPlanVersion = this.AdvancePlanRowVersion(planRow);

        var operationId = Guid.NewGuid();
        var opRow = InventoryOperationPersistence.CreateOperationRow(
            operationId,
            ownerId,
            completeOperationKind,
            command.IdempotencyKey,
            command.RequestHash,
            now
        );
        opRow.TargetPlanId = session.BrewPlanId;
        opRow.TargetSessionId = session.Id;
        this.unitOfWork.Add(opRow);

        var releasedReservations = new List<BrewSessionReleasedReservationSummary>(
            activeReservations.Count
        );
        foreach (var res in activeReservations)
        {
            var prevReserved = res.ReservedAmount;
            var newStatus =
                res.FulfilledAmount >= res.RequiredAmount
                    ? reservationStatusFulfilled
                    : reservationStatusReleased;
            var nextResVersion = this.AdvanceReservationRowVersion(res);
            res.Status = newStatus;
            res.ReservedAmount = 0m;
            res.UpdatedAt = now;

            this.unitOfWork.Add(
                new ReservationEventRow
                {
                    Id = Guid.NewGuid(),
                    UserId = ownerId,
                    ReservationId = res.Id,
                    OperationId = operationId,
                    ReservedDelta = prevReserved == 0m ? 0m : -prevReserved,
                    FulfilledDelta = 0m,
                    Reason = "SessionCompleted",
                    CreatedAt = now,
                }
            );

            releasedReservations.Add(
                new BrewSessionReleasedReservationSummary(
                    res.Id,
                    res.PlanIngredientId,
                    res.CanonicalIngredientId,
                    res.InventoryItemId,
                    res.RequiredAmount,
                    res.FulfilledAmount,
                    prevReserved,
                    res.RequiredUnit,
                    newStatus,
                    nextResVersion
                )
            );
        }

        var eventId = Guid.NewGuid();
        using var eventMetadata = BuildTerminalEventMetadata(
            command.Notes,
            reason: null,
            command.ReleaseEquipmentUseIds
        );
        var eventRow = new BrewEventRow
        {
            Id = eventId,
            UserId = ownerId,
            BrewSessionId = session.Id,
            OperationId = operationId,
            Kind = "SessionCompleted",
            OccurredAt = effectiveCompletedAt,
            Description = "Brew session completed.",
            Metadata = eventMetadata,
            CreatedAt = now,
        };
        this.unitOfWork.Add(eventRow);

        var releasedUseSummaries = usesToRelease
            .Select(u =>
            {
                equipmentMap.TryGetValue(u.EquipmentId, out var eq);
                return new BrewSessionEquipmentUseSummary(
                    u.Id,
                    u.EquipmentId,
                    u.PlanEquipmentId,
                    u.Role,
                    u.NameSnapshot,
                    eq?.Kind,
                    eq?.OperationalStatus,
                    u.CapacityMl,
                    u.Watts,
                    u.StartedAt,
                    effectiveCompletedAt,
                    eventId,
                    u.ConcurrencyVersion + 1
                );
            })
            .ToArray();

        var remainingUseSummaries = remainingOpenUses
            .Select(u =>
            {
                equipmentMap.TryGetValue(u.EquipmentId, out var eq);
                return ToEquipmentUseSummary(u, eq);
            })
            .ToArray();

        var result = new CompleteBrewSessionResult(
            operationId,
            session.Id,
            planRow.Id,
            previousStatus,
            session.Status,
            nextSessionVersion,
            planRow.Status,
            nextPlanVersion,
            effectiveCompletedAt,
            releasedUseSummaries,
            remainingUseSummaries,
            releasedReservations,
            warnings,
            ToEventSummary(eventRow),
            now,
            WasReplayed: false
        );

        using var auditDoc = BrewSessionPostBrewAuditSnapshots.CreateCompleteSessionAudit(result);
        var auditRow = CreateAuditRow(
            ownerId,
            operationId,
            session.Id,
            completeAuditAction,
            auditDoc,
            now
        );
        this.unitOfWork.Add(auditRow);

        // Phase 1: flush BrewEventRow + terminal session/plan/reservations before setting end_event_id.
        var saveErr1 = await this.SaveWithExceptionMappingAsync(cancellationToken);
        if (saveErr1 is not null)
        {
            return CommandResult<CompleteBrewSessionResult>.Failure(saveErr1);
        }

        if (usesToRelease.Count > 0)
        {
            foreach (var use in usesToRelease)
            {
                use.EndedAt = effectiveCompletedAt;
                use.EndEventId = eventId;
                use.UpdatedAt = now;
                this.AdvanceEquipmentUseRowVersion(use);
            }

            var saveErr2 = await this.SaveWithExceptionMappingAsync(cancellationToken);
            if (saveErr2 is not null)
            {
                return CommandResult<CompleteBrewSessionResult>.Failure(saveErr2);
            }
        }

        await transaction.CommitAsync(cancellationToken);
        this.DetachIfTracked(auditRow);
        this.DetachIfTracked(eventRow);

        return CommandResult<CompleteBrewSessionResult>.Success(result);
    }

    public async Task<CommandResult<CancelBrewSessionResult>> CancelSessionAsync(
        Guid ownerId,
        PreparedCancelBrewSession command,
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

        // Lock order: Idempotency -> OwnerStock -> OwnerPlan -> OwnerSession (full chain when confirming)
        var (replayDoc, replayOp, earlyError) = await this.TryBeginOperationAsync(
            ownerId,
            command.BrewSessionId,
            command.IdempotencyKey,
            cancelOperationKind,
            command.RequestHash,
            command.ExpectedSessionConcurrencyVersion,
            cancelAuditAction,
            acquireStockLock: command.ConfirmCancellation,
            acquirePlanLock: command.ConfirmCancellation,
            acquireSessionLock: true,
            transaction,
            cancellationToken
        );
        if (earlyError is not null)
        {
            return CommandResult<CancelBrewSessionResult>.Failure(earlyError);
        }

        if (replayDoc is not null && replayOp is not null)
        {
            using (replayDoc)
            {
                if (
                    !BrewSessionPostBrewAuditSnapshots.TryParseCancelSessionAudit(
                        replayDoc,
                        replayOp.Id,
                        replayOp.CommittedAt!.Value,
                        out var replayResult
                    )
                    || replayResult is null
                    || !IsValidCancelReplay(
                        replayResult,
                        command,
                        replayOp.Id,
                        replayOp.TargetPlanId,
                        replayOp.CommittedAt!.Value
                    )
                )
                {
                    await transaction.RollbackCleanAsync(cancellationToken);
                    return CommandResult<CancelBrewSessionResult>.Failure(
                        new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey")
                    );
                }

                await transaction.RollbackCleanAsync(cancellationToken);
                return CommandResult<CancelBrewSessionResult>.Success(replayResult);
            }
        }

        var isPreview = !command.ConfirmCancellation;
        var (session, sessionErr) = await this.LoadOwnedSessionForUpdateAsync(
            ownerId,
            command.BrewSessionId,
            command.ExpectedSessionConcurrencyVersion,
            requireActiveStatus: true,
            cancellationToken,
            asNoTracking: isPreview
        );
        if (sessionErr is not null)
        {
            return await RollbackCleanAndFailAsync<CancelBrewSessionResult>(
                transaction,
                sessionErr,
                cancellationToken
            );
        }

        var now = InventoryAuditJson.TruncateToUtcMicroseconds(this.timeProvider.GetUtcNow());
        var effectiveCancelledAt = command.CancelledAt ?? now;
        if (effectiveCancelledAt < session!.StartedAt)
        {
            return await RollbackCleanAndFailAsync<CancelBrewSessionResult>(
                transaction,
                new CommandError(CommandFailureKind.InvalidRequest, "CancelledAt"),
                cancellationToken
            );
        }

        var planQuery = this.unitOfWork.GetTable<BrewPlanRow>();
        if (isPreview)
        {
            planQuery = planQuery.AsNoTracking();
        }

        var planRow = await planQuery.SingleOrDefaultAsync(
            p => p.UserId == ownerId && p.Id == session.BrewPlanId,
            cancellationToken
        );
        if (planRow is null)
        {
            return await RollbackCleanAndFailAsync<CancelBrewSessionResult>(
                transaction,
                new CommandError(CommandFailureKind.InvalidData, "BrewPlanId"),
                cancellationToken
            );
        }

        var recordedUsages = await (
            from u in this.unitOfWork.GetTable<BrewIngredientUsageRow>().AsNoTracking()
            join r in this.unitOfWork.GetTable<BrewUsageRevisionRow>().AsNoTracking()
                on new { u.UserId, RevisionId = u.CurrentRevisionId } equals new
                {
                    r.UserId,
                    RevisionId = (Guid?)r.Id,
                }
            where u.UserId == ownerId && u.BrewSessionId == session.Id && !r.IsVoid
            orderby r.CreatedAt, u.Id
            select new BrewSessionCancellationUsageItem(
                u.Id,
                r.Id,
                u.InventoryItemId,
                u.CanonicalIngredientId,
                u.StockMode,
                r.OriginalName,
                r.Amount,
                r.Unit
            )
        ).ToListAsync(cancellationToken);

        var reservationsQuery = this.unitOfWork.GetTable<InventoryReservationRow>();
        if (isPreview)
        {
            reservationsQuery = reservationsQuery.AsNoTracking();
        }

        var activeReservations = await reservationsQuery
            .Where(r =>
                r.UserId == ownerId
                && r.BrewPlanId == session.BrewPlanId
                && r.Status == reservationStatusActive
            )
            .OrderBy(r => r.CreatedAt)
            .ThenBy(r => r.Id)
            .ToListAsync(cancellationToken);

        var openUses = await this
            .unitOfWork.GetTable<BrewEquipmentUseRow>()
            .AsNoTracking()
            .Where(u => u.UserId == ownerId && u.BrewSessionId == session.Id && u.EndedAt == null)
            .OrderBy(u => u.StartedAt)
            .ThenBy(u => u.Id)
            .ToListAsync(cancellationToken);

        var openEqIds = openUses.Select(u => u.EquipmentId).Distinct().ToArray();
        var equipmentMap =
            openEqIds.Length == 0
                ? new Dictionary<Guid, EquipmentRow>()
                : await this
                    .unitOfWork.GetTable<EquipmentRow>()
                    .AsNoTracking()
                    .Where(e => e.UserId == ownerId && openEqIds.Contains(e.Id))
                    .ToDictionaryAsync(e => e.Id, cancellationToken);

        var openUseSummaries = openUses
            .Select(u =>
            {
                equipmentMap.TryGetValue(u.EquipmentId, out var eq);
                return ToEquipmentUseSummary(u, eq);
            })
            .ToArray();

        var previewWarnings = new List<BrewSessionPostBrewWarning>(openUseSummaries.Length);
        foreach (var openUse in openUseSummaries)
        {
            previewWarnings.Add(
                new BrewSessionPostBrewWarning(
                    "OccupiedEquipmentWillNotBeAutoReleased",
                    $"Equipment '{openUse.NameSnapshot}' will remain occupied if cancelled; release it explicitly when emptied.",
                    EquipmentId: openUse.EquipmentId,
                    EquipmentUseId: openUse.EquipmentUseId
                )
            );
        }

        if (isPreview)
        {
            var previewReservations = activeReservations
                .Select(r => new BrewSessionReleasedReservationSummary(
                    r.Id,
                    r.PlanIngredientId,
                    r.CanonicalIngredientId,
                    r.InventoryItemId,
                    r.RequiredAmount,
                    r.FulfilledAmount,
                    r.ReservedAmount,
                    r.RequiredUnit,
                    reservationStatusCancelled,
                    r.ConcurrencyVersion
                ))
                .ToArray();

            var previewIssuedAt = InventoryAuditJson.TruncateToUtcMicroseconds(
                this.timeProvider.GetUtcNow()
            );
            var previewExpiresAt = previewIssuedAt + cancellationConfirmationLifetime;
            var cancellationPreview = BuildCancellationPreview(
                ownerId,
                command,
                session,
                planRow,
                recordedUsages,
                activeReservations,
                openUseSummaries,
                previewWarnings,
                previewIssuedAt,
                previewExpiresAt
            );

            await transaction.RollbackCleanAsync(cancellationToken);
            return CommandResult<CancelBrewSessionResult>.Success(
                new CancelBrewSessionResult(
                    Cancelled: false,
                    RequiresUsageReviewConfirmation: true,
                    OperationId: null,
                    session.Id,
                    planRow.Id,
                    session.Status,
                    session.Status,
                    session.ConcurrencyVersion,
                    planRow.Status,
                    PlanConcurrencyVersion: null,
                    CancelledAt: null,
                    recordedUsages,
                    previewReservations,
                    openUseSummaries,
                    previewWarnings,
                    RecordedEvent: null,
                    CommittedAt: null,
                    WasReplayed: false,
                    CancellationPreview: cancellationPreview
                )
            );
        }

        var staleErr = await this.VerifyCancellationFactsNotStaleAsync(
            ownerId,
            session,
            planRow,
            activeReservations,
            cancellationToken
        );
        if (staleErr is not null)
        {
            return await RollbackCleanAndFailAsync<CancelBrewSessionResult>(
                transaction,
                staleErr,
                cancellationToken
            );
        }

        var (verifiedConfirmation, confirmationErr) =
            await this.ValidateTrustedCancellationConfirmationAsync(
                ownerId,
                command,
                session,
                planRow,
                recordedUsages,
                activeReservations,
                openUseSummaries,
                previewWarnings,
                cancellationToken
            );
        if (confirmationErr is not null)
        {
            return await RollbackCleanAndFailAsync<CancelBrewSessionResult>(
                transaction,
                confirmationErr,
                cancellationToken
            );
        }

        if (planRow.ConcurrencyVersion == long.MaxValue)
        {
            return await RollbackCleanAndFailAsync<CancelBrewSessionResult>(
                transaction,
                new CommandError(CommandFailureKind.Conflict, "ExpectedSessionConcurrencyVersion"),
                cancellationToken
            );
        }

        foreach (var res in activeReservations)
        {
            if (res.ConcurrencyVersion == long.MaxValue)
            {
                return await RollbackCleanAndFailAsync<CancelBrewSessionResult>(
                    transaction,
                    new CommandError(
                        CommandFailureKind.Conflict,
                        "ExpectedSessionConcurrencyVersion"
                    ),
                    cancellationToken
                );
            }
        }

        var previousStatus = session.Status;
        session.Status = statusCancelled;
        session.CancelledAt = effectiveCancelledAt;
        session.UpdatedAt = now;
        var nextSessionVersion = this.AdvanceSessionRowVersion(
            session,
            command.ExpectedSessionConcurrencyVersion
        );

        planRow.Status = statusCancelled;
        planRow.UpdatedAt = now;
        var nextPlanVersion = this.AdvancePlanRowVersion(planRow);

        var operationId = Guid.NewGuid();
        var opRow = InventoryOperationPersistence.CreateOperationRow(
            operationId,
            ownerId,
            cancelOperationKind,
            command.IdempotencyKey,
            command.RequestHash,
            now
        );
        opRow.TargetPlanId = session.BrewPlanId;
        opRow.TargetSessionId = session.Id;
        opRow.ConfirmedPreviewHash = verifiedConfirmation!.PreviewHash;
        opRow.ConfirmedAt = verifiedConfirmation.ConfirmedAtUtc;
        opRow.ConfirmationSourceMessageId = verifiedConfirmation.SourceMessageId;
        opRow.ConfirmationCallbackDigest = verifiedConfirmation.CallbackDigestCopy;
        this.unitOfWork.Add(opRow);

        var reservationReason = command.Reason ?? "SessionCancelled";
        var releasedReservations = new List<BrewSessionReleasedReservationSummary>(
            activeReservations.Count
        );
        foreach (var res in activeReservations)
        {
            var prevReserved = res.ReservedAmount;
            var nextResVersion = this.AdvanceReservationRowVersion(res);
            res.Status = reservationStatusCancelled;
            res.ReservedAmount = 0m;
            res.UpdatedAt = now;

            this.unitOfWork.Add(
                new ReservationEventRow
                {
                    Id = Guid.NewGuid(),
                    UserId = ownerId,
                    ReservationId = res.Id,
                    OperationId = operationId,
                    ReservedDelta = prevReserved == 0m ? 0m : -prevReserved,
                    FulfilledDelta = 0m,
                    Reason = reservationReason,
                    CreatedAt = now,
                }
            );

            releasedReservations.Add(
                new BrewSessionReleasedReservationSummary(
                    res.Id,
                    res.PlanIngredientId,
                    res.CanonicalIngredientId,
                    res.InventoryItemId,
                    res.RequiredAmount,
                    res.FulfilledAmount,
                    prevReserved,
                    res.RequiredUnit,
                    reservationStatusCancelled,
                    nextResVersion
                )
            );
        }

        var cancelWarnings = new List<BrewSessionPostBrewWarning>(openUseSummaries.Length);
        foreach (var openUse in openUseSummaries)
        {
            cancelWarnings.Add(
                new BrewSessionPostBrewWarning(
                    "OccupiedEquipmentRemains",
                    $"Equipment '{openUse.NameSnapshot}' remains occupied after cancellation until explicitly released.",
                    EquipmentId: openUse.EquipmentId,
                    EquipmentUseId: openUse.EquipmentUseId
                )
            );
        }

        using var eventMetadata = BuildTerminalEventMetadata(
            command.Notes,
            command.Reason,
            releaseEquipmentUseIds: null
        );
        var eventRow = new BrewEventRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            BrewSessionId = session.Id,
            OperationId = operationId,
            Kind = "SessionCancelled",
            OccurredAt = effectiveCancelledAt,
            Description = command.Reason is null
                ? "Brew session cancelled."
                : $"Brew session cancelled: {command.Reason}",
            Metadata = eventMetadata,
            CreatedAt = now,
        };
        this.unitOfWork.Add(eventRow);

        var result = new CancelBrewSessionResult(
            Cancelled: true,
            RequiresUsageReviewConfirmation: false,
            operationId,
            session.Id,
            planRow.Id,
            previousStatus,
            session.Status,
            nextSessionVersion,
            planRow.Status,
            nextPlanVersion,
            effectiveCancelledAt,
            recordedUsages,
            releasedReservations,
            openUseSummaries,
            cancelWarnings,
            ToEventSummary(eventRow),
            now,
            WasReplayed: false
        );

        using var auditDoc = BrewSessionPostBrewAuditSnapshots.CreateCancelSessionAudit(result);
        var auditRow = CreateAuditRow(
            ownerId,
            operationId,
            session.Id,
            cancelAuditAction,
            auditDoc,
            now
        );
        this.unitOfWork.Add(auditRow);

        var saveErr = await this.SaveWithExceptionMappingAsync(cancellationToken);
        if (saveErr is not null)
        {
            return CommandResult<CancelBrewSessionResult>.Failure(saveErr);
        }

        var commitNow = InventoryAuditJson.TruncateToUtcMicroseconds(this.timeProvider.GetUtcNow());
        if (commitNow >= verifiedConfirmation.ExpiresAtUtc)
        {
            await transaction.DisposeAsync();
            this.DetachIfTracked(auditRow);
            this.DetachIfTracked(eventRow);
            return CommandResult<CancelBrewSessionResult>.Failure(
                new CommandError(CommandFailureKind.Conflict, "ConfirmedPreviewHash")
            );
        }

        if (
            !await transaction.TryCommitBeforeAsync(
                verifiedConfirmation.ExpiresAtUtc,
                this.timeProvider,
                cancellationToken
            )
        )
        {
            this.DetachIfTracked(auditRow);
            this.DetachIfTracked(eventRow);
            return CommandResult<CancelBrewSessionResult>.Failure(
                new CommandError(CommandFailureKind.Conflict, "ConfirmedPreviewHash")
            );
        }

        this.DetachIfTracked(auditRow);
        this.DetachIfTracked(eventRow);

        return CommandResult<CancelBrewSessionResult>.Success(result);
    }

    private static JsonDocument? BuildTerminalEventMetadata(
        string? notes,
        string? reason,
        IReadOnlyList<Guid>? releaseEquipmentUseIds
    )
    {
        if (
            notes is null
            && reason is null
            && (releaseEquipmentUseIds is null || releaseEquipmentUseIds.Count == 0)
        )
        {
            return null;
        }

        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            if (reason is not null)
            {
                writer.WriteString("reason", reason);
            }

            if (releaseEquipmentUseIds is { Count: > 0 })
            {
                writer.WritePropertyName("releasedEquipmentUseIds");
                writer.WriteStartArray();
                foreach (var id in releaseEquipmentUseIds)
                {
                    writer.WriteStringValue(id);
                }

                writer.WriteEndArray();
            }

            if (notes is not null)
            {
                writer.WriteString("notes", notes);
            }

            writer.WriteEndObject();
        }

        return JsonDocument.Parse(stream.ToArray());
    }
}
