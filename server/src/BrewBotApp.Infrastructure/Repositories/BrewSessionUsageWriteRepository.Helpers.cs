using System.Text.Json;
using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Inventory.Balances;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed partial class BrewSessionUsageWriteRepository
{
    private static void ValidateOwner(Guid ownerId)
    {
        if (ownerId == Guid.Empty)
        {
            throw new ArgumentException("Owner id must not be empty.", nameof(ownerId));
        }
    }

    private static bool IsTerminalSessionStatus(string status) =>
        string.Equals(status, "Completed", StringComparison.Ordinal)
        || string.Equals(status, "Cancelled", StringComparison.Ordinal);

    private static bool IsActiveSessionStatus(string status) =>
        string.Equals(status, "Brewing", StringComparison.Ordinal)
        || string.Equals(status, "Fermenting", StringComparison.Ordinal)
        || string.Equals(status, "Packaging", StringComparison.Ordinal);

    private static async Task<
        CommandResult<BrewIngredientUsageOperationResult>
    > RollbackCleanAndFailAsync(
        IUnitOfWorkTransaction transaction,
        CommandError error,
        CancellationToken cancellationToken
    )
    {
        await transaction.RollbackCleanAsync(cancellationToken);
        return CommandResult<BrewIngredientUsageOperationResult>.Failure(error);
    }

    private async Task<(
        CommandResult<BrewIngredientUsageOperationResult>? ReplayResult,
        CommandError? Error
    )> TryBeginIdempotentOperationAsync(
        Guid ownerId,
        string idempotencyKey,
        string operationKind,
        string requestHash,
        long expectedSessionConcurrencyVersion,
        string auditAction,
        bool acquireStockLock,
        bool acquirePlanLock,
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
                return (null, replayError);
            }

            var (payload, auditError) = await this.LoadAndParseUsageAuditAsync(
                ownerId,
                existing.Id,
                auditAction,
                existing.CommittedAt!.Value,
                cancellationToken
            );
            if (auditError is not null)
            {
                await transaction.RollbackCleanAsync(cancellationToken);
                return (null, auditError);
            }

            await transaction.RollbackCleanAsync(cancellationToken);
            return (CommandResult<BrewIngredientUsageOperationResult>.Success(payload!), null);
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

        await BrewSessionWriteLocks.AcquireOwnerSessionLockAsync(
            this.dbContext,
            ownerId,
            cancellationToken
        );

        return (null, null);
    }

    private async Task<(
        BrewIngredientUsageOperationResult? Payload,
        CommandError? Error
    )> LoadAndParseUsageAuditAsync(
        Guid ownerId,
        Guid operationId,
        string action,
        DateTimeOffset committedAt,
        CancellationToken cancellationToken
    )
    {
        var audits = await this
            .unitOfWork.GetTable<DomainAuditRow>()
            .AsNoTracking()
            .Where(a =>
                a.UserId == ownerId
                && a.OperationId == operationId
                && a.EntityKind == auditEntityKind
                && a.Action == action
            )
            .Select(a => a.Details)
            .ToListAsync(cancellationToken);

        if (audits.Count != 1)
        {
            foreach (var doc in audits)
            {
                doc?.Dispose();
            }

            return (null, new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey"));
        }

        var singleDoc = audits[0];
        var requireAssociationPreview = string.Equals(
            action,
            associateTxAuditAction,
            StringComparison.Ordinal
        );
        try
        {
            if (
                !BrewSessionUsageAuditSnapshots.TryParseOperationAudit(
                    singleDoc,
                    operationId,
                    committedAt,
                    requireAssociationPreview,
                    out var parsed
                ) || parsed is null
            )
            {
                return (null, new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey"));
            }

            return (parsed, null);
        }
        finally
        {
            singleDoc?.Dispose();
        }
    }

    private async Task<(
        BrewSessionRow? Session,
        CommandError? Error
    )> LoadOwnedSessionForUsageMutationAsync(
        Guid ownerId,
        Guid brewSessionId,
        long expectedConcurrencyVersion,
        CancellationToken cancellationToken
    )
    {
        var session = await this
            .unitOfWork.GetTable<BrewSessionRow>()
            .SingleOrDefaultAsync(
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
        InventoryItemRow? Package,
        CommandError? Error
    )> LoadOwnedPackageForUsageAsync(
        Guid ownerId,
        Guid packageId,
        long? expectedConcurrencyVersion,
        string notFoundField,
        string versionField,
        CancellationToken cancellationToken
    )
    {
        var package = await this
            .unitOfWork.GetTable<InventoryItemRow>()
            .SingleOrDefaultAsync(i => i.UserId == ownerId && i.Id == packageId, cancellationToken);

        if (package is null)
        {
            return (null, new CommandError(CommandFailureKind.NotFound, notFoundField));
        }

        if (package.ArchivedAt.HasValue)
        {
            return (null, new CommandError(CommandFailureKind.Conflict, notFoundField));
        }

        if (package.ConcurrencyVersion == long.MaxValue)
        {
            return (null, new CommandError(CommandFailureKind.Conflict, versionField));
        }

        if (
            expectedConcurrencyVersion.HasValue
            && package.ConcurrencyVersion != expectedConcurrencyVersion.Value
        )
        {
            return (null, new CommandError(CommandFailureKind.Conflict, versionField));
        }

        return (package, null);
    }

    private Task<bool> PlanIngredientExistsAsync(
        Guid ownerId,
        Guid brewPlanId,
        Guid planRevisionId,
        Guid planIngredientId,
        CancellationToken cancellationToken
    ) =>
        this
            .unitOfWork.GetTable<BrewPlanIngredientRow>()
            .AsNoTracking()
            .AnyAsync(
                pi =>
                    pi.UserId == ownerId
                    && pi.BrewPlanId == brewPlanId
                    && pi.PlanRevisionId == planRevisionId
                    && pi.Id == planIngredientId,
                cancellationToken
            );

    private async Task<(
        Guid? ResolvedCanonicalIngredientId,
        CommandError? Error
    )> ResolveAndValidateAssumedAvailableAsync(
        Guid ownerId,
        Guid brewPlanId,
        Guid planRevisionId,
        Guid? requestedCanonicalIngredientId,
        Guid? planIngredientId,
        CancellationToken cancellationToken
    )
    {
        Guid? resolvedCanonicalId = requestedCanonicalIngredientId;
        var planLineAuthorizes = false;

        if (planIngredientId.HasValue)
        {
            var planLine = await this
                .unitOfWork.GetTable<BrewPlanIngredientRow>()
                .AsNoTracking()
                .Where(pi =>
                    pi.UserId == ownerId
                    && pi.BrewPlanId == brewPlanId
                    && pi.PlanRevisionId == planRevisionId
                    && pi.Id == planIngredientId.Value
                )
                .Select(pi => new { pi.StockMode, pi.CanonicalIngredientId })
                .SingleOrDefaultAsync(cancellationToken);

            if (planLine is null)
            {
                return (null, new CommandError(CommandFailureKind.NotFound, "PlanIngredientId"));
            }

            if (planLine.CanonicalIngredientId.HasValue)
            {
                if (
                    requestedCanonicalIngredientId.HasValue
                    && requestedCanonicalIngredientId.Value != planLine.CanonicalIngredientId.Value
                )
                {
                    return (
                        null,
                        new CommandError(CommandFailureKind.InvalidRequest, "CanonicalIngredientId")
                    );
                }

                resolvedCanonicalId =
                    requestedCanonicalIngredientId ?? planLine.CanonicalIngredientId;
                planLineAuthorizes = string.Equals(
                    planLine.StockMode,
                    stockModeAssumed,
                    StringComparison.Ordinal
                );
            }
            else if (!requestedCanonicalIngredientId.HasValue)
            {
                resolvedCanonicalId = null;
                planLineAuthorizes = string.Equals(
                    planLine.StockMode,
                    stockModeAssumed,
                    StringComparison.Ordinal
                );
            }
        }

        if (resolvedCanonicalId.HasValue)
        {
            var canonicalExists = await this
                .unitOfWork.GetTable<CanonicalIngredientRow>()
                .AsNoTracking()
                .AnyAsync(c => c.Id == resolvedCanonicalId.Value, cancellationToken);

            if (!canonicalExists)
            {
                return (
                    null,
                    new CommandError(CommandFailureKind.NotFound, "CanonicalIngredientId")
                );
            }

            var policyMode = await this
                .unitOfWork.GetTable<IngredientStockPolicyRow>()
                .AsNoTracking()
                .Where(p =>
                    p.UserId == ownerId && p.CanonicalIngredientId == resolvedCanonicalId.Value
                )
                .Select(p => p.Mode)
                .SingleOrDefaultAsync(cancellationToken);

            if (string.Equals(policyMode, stockModeTracked, StringComparison.Ordinal))
            {
                return (null, new CommandError(CommandFailureKind.Conflict, "StockMode"));
            }

            if (
                string.Equals(policyMode, stockModeAssumed, StringComparison.Ordinal)
                || planLineAuthorizes
            )
            {
                return (resolvedCanonicalId, null);
            }

            return (null, new CommandError(CommandFailureKind.Conflict, "StockMode"));
        }

        if (planLineAuthorizes)
        {
            return (null, null);
        }

        return (null, new CommandError(CommandFailureKind.Conflict, "StockMode"));
    }

    private Task<Guid?> LoadLatestValuationIdAsync(
        Guid ownerId,
        Guid inventoryItemId,
        CancellationToken cancellationToken
    ) =>
        this
            .unitOfWork.GetTable<InventoryValuationRow>()
            .AsNoTracking()
            .Where(v => v.UserId == ownerId && v.InventoryItemId == inventoryItemId)
            .OrderByDescending(v => v.CreatedAt)
            .ThenByDescending(v => v.Id)
            .Select(v => (Guid?)v.Id)
            .FirstOrDefaultAsync(cancellationToken);

    private async Task<BrewSessionReservationImpactCalculator.ReservationImpactPlan> ComputeDeductionImpactPlanAsync(
        Guid ownerId,
        Guid sessionPlanId,
        Guid sessionPlanRevisionId,
        bool sessionIsTerminal,
        Guid? resolvedPlanIngredientId,
        InventoryItemRow package,
        decimal previousPackageAmount,
        decimal resultingPackageAmount,
        Guid? targetAffectedPlanId,
        CancellationToken cancellationToken
    )
    {
        var ownReservation = await this.FindMatchingOwnPlanReservationAsync(
            ownerId,
            sessionPlanId,
            sessionPlanRevisionId,
            sessionIsTerminal,
            resolvedPlanIngredientId,
            package.InitialUnit,
            cancellationToken
        );

        IReadOnlyList<InventoryReservationShortfallCalculator.PoolPackageBalance> poolPackages;
        if (package.CanonicalIngredientId is Guid cid)
        {
            poolPackages = await this
                .unitOfWork.GetTable<InventoryItemRow>()
                .AsNoTracking()
                .Where(i =>
                    i.UserId == ownerId
                    && i.ArchivedAt == null
                    && i.CanonicalIngredientId == cid
                    && i.InitialUnit == package.InitialUnit
                )
                .Select(i => new InventoryReservationShortfallCalculator.PoolPackageBalance(
                    i.Id,
                    i.Id == package.Id ? previousPackageAmount : i.CurrentAmount
                ))
                .ToListAsync(cancellationToken);
        }
        else
        {
            poolPackages =
            [
                new InventoryReservationShortfallCalculator.PoolPackageBalance(
                    package.Id,
                    previousPackageAmount
                ),
            ];
        }

        var poolPackageIds = poolPackages.Select(p => p.PackageId).ToArray();
        var otherReservations = await this
            .unitOfWork.GetTable<InventoryReservationRow>()
            .AsNoTracking()
            .Where(r =>
                r.UserId == ownerId
                && r.BrewPlanId != sessionPlanId
                && r.Status == "Active"
                && r.RequiredUnit == package.InitialUnit
                && r.ReservedAmount > 0m
                && (
                    (r.InventoryItemId != null && poolPackageIds.Contains(r.InventoryItemId.Value))
                    || (
                        package.CanonicalIngredientId != null
                        && r.InventoryItemId == null
                        && r.CanonicalIngredientId == package.CanonicalIngredientId
                    )
                )
            )
            .Join(
                this.unitOfWork.GetTable<BrewPlanRow>().AsNoTracking(),
                r => new { r.UserId, Id = r.BrewPlanId },
                p => new { p.UserId, p.Id },
                (r, p) => new { Res = r, Plan = p }
            )
            .Join(
                this.unitOfWork.GetTable<BrewPlanRevisionRow>().AsNoTracking(),
                x => new
                {
                    x.Plan.UserId,
                    PlanId = x.Plan.Id,
                    RevId = x.Plan.CurrentRevisionId,
                },
                rev => new
                {
                    rev.UserId,
                    PlanId = rev.BrewPlanId,
                    RevId = rev.Id,
                },
                (x, rev) =>
                    new BrewSessionReservationImpactCalculator.OtherPlanReservationSnapshot(
                        x.Res.Id,
                        x.Res.BrewPlanId,
                        rev.NameSnapshot,
                        x.Plan.ScheduledAt,
                        x.Plan.ScheduledOn,
                        x.Res.InventoryItemId,
                        x.Res.CanonicalIngredientId,
                        x.Res.RequiredAmount,
                        x.Res.FulfilledAmount,
                        x.Res.ReservedAmount,
                        x.Res.RequiredUnit
                    )
            )
            .ToListAsync(cancellationToken);

        return BrewSessionReservationImpactCalculator.ComputeForStockDeduction(
            sessionPlanId,
            package.Id,
            package.CanonicalIngredientId,
            package.InitialUnit,
            previousPackageAmount,
            resultingPackageAmount,
            poolPackages,
            ownReservation,
            otherReservations,
            targetAffectedPlanId
        );
    }

    private async Task<BrewSessionReservationImpactCalculator.OwnPlanReservationSnapshot?> FindMatchingOwnPlanReservationAsync(
        Guid ownerId,
        Guid sessionPlanId,
        Guid sessionPlanRevisionId,
        bool sessionIsTerminal,
        Guid? resolvedPlanIngredientId,
        string unit,
        CancellationToken cancellationToken
    )
    {
        if (sessionIsTerminal || !resolvedPlanIngredientId.HasValue)
        {
            return null;
        }

        return await this
            .unitOfWork.GetTable<InventoryReservationRow>()
            .AsNoTracking()
            .Where(r =>
                r.UserId == ownerId
                && r.BrewPlanId == sessionPlanId
                && r.PlanRevisionId == sessionPlanRevisionId
                && r.PlanIngredientId == resolvedPlanIngredientId.Value
                && r.RequiredUnit == unit
                && r.Status == "Active"
            )
            .Select(r => new BrewSessionReservationImpactCalculator.OwnPlanReservationSnapshot(
                r.Id,
                r.BrewPlanId,
                r.PlanIngredientId,
                r.CanonicalIngredientId,
                r.InventoryItemId,
                r.RequiredAmount,
                r.FulfilledAmount,
                r.ReservedAmount,
                r.RequiredUnit,
                r.Status
            ))
            .SingleOrDefaultAsync(cancellationToken);
    }

    private async Task ApplyReservationImpactPlanAsync(
        Guid ownerId,
        Guid operationId,
        BrewSessionReservationImpactCalculator.ReservationImpactPlan impactPlan,
        DateTimeOffset now,
        CancellationToken cancellationToken
    )
    {
        if (impactPlan.OwnPlanAdjustment is { } ownAdj)
        {
            var ownRow = await this
                .unitOfWork.GetTable<InventoryReservationRow>()
                .SingleOrDefaultAsync(
                    r => r.UserId == ownerId && r.Id == ownAdj.ReservationId,
                    cancellationToken
                );
            if (ownRow is not null)
            {
                ownRow.FulfilledAmount = ownAdj.NewFulfilledAmount;
                ownRow.ReservedAmount = ownAdj.NewReservedAmount;
                ownRow.Status = ownAdj.ResultingStatus;
                ownRow.UpdatedAt = now;
                this.MarkUpdatedAtModified(ownRow);

                this.unitOfWork.Add(
                    new ReservationEventRow
                    {
                        Id = Guid.NewGuid(),
                        UserId = ownerId,
                        ReservationId = ownRow.Id,
                        OperationId = operationId,
                        ReservedDelta = ownAdj.ReservedDelta,
                        FulfilledDelta = ownAdj.FulfilledDelta,
                        Reason = ownAdj.Reason,
                        CreatedAt = now,
                    }
                );
            }
        }

        if (impactPlan.OtherPlanReductions.Count > 0)
        {
            var resIds = impactPlan.OtherPlanReductions.Select(r => r.ReservationId).ToArray();
            var rowsById = await this
                .unitOfWork.GetTable<InventoryReservationRow>()
                .Where(r => r.UserId == ownerId && resIds.Contains(r.Id))
                .ToDictionaryAsync(r => r.Id, cancellationToken);

            foreach (var red in impactPlan.OtherPlanReductions)
            {
                if (!rowsById.TryGetValue(red.ReservationId, out var row))
                {
                    continue;
                }

                row.ReservedAmount = red.ResultingReservedAmount;
                row.Status = red.ResultingStatus;
                row.UpdatedAt = now;
                this.MarkUpdatedAtModified(row);

                this.unitOfWork.Add(
                    new ReservationEventRow
                    {
                        Id = Guid.NewGuid(),
                        UserId = ownerId,
                        ReservationId = row.Id,
                        OperationId = operationId,
                        ReservedDelta = -red.ReductionAmount,
                        FulfilledDelta = 0m,
                        Reason = "CrossPlanSessionUsageImpact",
                        CreatedAt = now,
                    }
                );

                this.unitOfWork.Add(
                    new OperationPlanImpactRow
                    {
                        Id = Guid.NewGuid(),
                        UserId = ownerId,
                        OperationId = operationId,
                        ReservationId = row.Id,
                        ReservedReduction = red.ReductionAmount,
                        ResultingDeficit = red.ResultingDeficitAmount,
                        CreatedAt = now,
                    }
                );
            }
        }
    }

    private async Task ReverseOwnPlanReservationIfActiveAsync(
        Guid ownerId,
        BrewSessionRow session,
        Guid? planIngredientId,
        decimal returnedAmount,
        Guid operationId,
        DateTimeOffset now,
        CancellationToken cancellationToken
    )
    {
        if (!IsActiveSessionStatus(session.Status) || returnedAmount <= 0m)
        {
            return;
        }

        InventoryReservationRow? ownRow = null;
        if (planIngredientId.HasValue)
        {
            ownRow = await this
                .unitOfWork.GetTable<InventoryReservationRow>()
                .SingleOrDefaultAsync(
                    r =>
                        r.UserId == ownerId
                        && r.BrewPlanId == session.BrewPlanId
                        && r.PlanRevisionId == session.PlanRevisionId
                        && r.PlanIngredientId == planIngredientId.Value,
                    cancellationToken
                );
        }

        if (ownRow is null)
        {
            return;
        }

        var snapshot = new BrewSessionReservationImpactCalculator.OwnPlanReservationSnapshot(
            ownRow.Id,
            ownRow.BrewPlanId,
            ownRow.PlanIngredientId,
            ownRow.CanonicalIngredientId,
            ownRow.InventoryItemId,
            ownRow.RequiredAmount,
            ownRow.FulfilledAmount,
            ownRow.ReservedAmount,
            ownRow.RequiredUnit,
            ownRow.Status
        );

        var reversal = BrewSessionReservationImpactCalculator.ComputeOwnPlanReversal(
            snapshot,
            returnedAmount,
            sessionIsActive: true
        );
        if (reversal is null)
        {
            return;
        }

        ownRow.FulfilledAmount = reversal.NewFulfilledAmount;
        ownRow.ReservedAmount = reversal.NewReservedAmount;
        ownRow.Status = reversal.ResultingStatus;
        ownRow.UpdatedAt = now;
        this.MarkUpdatedAtModified(ownRow);

        this.unitOfWork.Add(
            new ReservationEventRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                ReservationId = ownRow.Id,
                OperationId = operationId,
                ReservedDelta = reversal.ReservedDelta,
                FulfilledDelta = reversal.FulfilledDelta,
                Reason = reversal.Reason,
                CreatedAt = now,
            }
        );
    }

    private async Task FulfillOwnPlanReservationOnAssociationAsync(
        Guid ownerId,
        Guid sessionPlanId,
        Guid sessionPlanRevisionId,
        bool sessionIsTerminal,
        Guid? resolvedPlanIngredientId,
        InventoryItemRow package,
        decimal amount,
        Guid operationId,
        DateTimeOffset now,
        CancellationToken cancellationToken
    )
    {
        var ownSnapshot = await this.FindMatchingOwnPlanReservationAsync(
            ownerId,
            sessionPlanId,
            sessionPlanRevisionId,
            sessionIsTerminal,
            resolvedPlanIngredientId,
            package.InitialUnit,
            cancellationToken
        );
        if (ownSnapshot is null)
        {
            return;
        }

        var impact = BrewSessionReservationImpactCalculator.ComputeForStockDeduction(
            sessionPlanId,
            package.Id,
            package.CanonicalIngredientId,
            package.InitialUnit,
            amount,
            0m,
            [],
            ownSnapshot,
            []
        );

        if (impact.OwnPlanAdjustment is { } ownAdj)
        {
            await this.ApplyReservationImpactPlanAsync(
                ownerId,
                operationId,
                impact,
                now,
                cancellationToken
            );
        }
    }

    private long AdvanceSessionRowVersion(BrewSessionRow row, long expectedConcurrencyVersion)
    {
        var nextVersion = checked(expectedConcurrencyVersion + 1L);
        var entry = this.dbContext.Entry(row);
        if (entry.State != EntityState.Detached)
        {
            entry.Property(nameof(BrewSessionRow.UpdatedAt)).IsModified = true;
        }
        else
        {
            row.ConcurrencyVersion = nextVersion;
        }

        return nextVersion;
    }

    private async Task<CommandError?> CommitTwoPhaseUsageRevisionAsync(
        IUnitOfWorkTransaction transaction,
        BrewSessionRow session,
        Guid ownerId,
        long nextSessionVersion,
        DateTimeOffset operationAtUtc,
        BrewIngredientUsageRow newUsageRow,
        Guid newRevisionId,
        bool advanceUsageVersion,
        CancellationToken cancellationToken,
        DateTimeOffset? confirmationExpiresAtUtc = null
    )
    {
        await this.unitOfWork.SaveChangesAsync(cancellationToken);

        newUsageRow.CurrentRevisionId = newRevisionId;
        if (!advanceUsageVersion)
        {
            using var suppressed = this.dbContext.SuppressConcurrencyVersionAdvance();
            await this.unitOfWork.SaveChangesAsync(cancellationToken);
        }
        else
        {
            await this.unitOfWork.SaveChangesAsync(cancellationToken);
        }

        var recalcResult = await this.actualResultAutoRecalculator.ApplyAfterDomainFlushAsync(
            session,
            new BrewActualResultWriteContext(
                ownerId,
                session.Id,
                nextSessionVersion,
                operationAtUtc
            ),
            cancellationToken
        );
        if (!recalcResult.IsSuccess)
        {
            return recalcResult.Error
                ?? new CommandError(CommandFailureKind.InvalidData, "Calculation");
        }

        if (confirmationExpiresAtUtc is DateTimeOffset expiresAt)
        {
            var commitNow = BrewSessionBoilStepValidation.NormalizeUtcToMicroseconds(
                this.timeProvider.GetUtcNow()
            );
            if (commitNow >= expiresAt)
            {
                await transaction.DisposeAsync();
                return new CommandError(CommandFailureKind.Conflict, "ConfirmedPreviewHash");
            }
        }

        await transaction.CommitAsync(cancellationToken);
        return null;
    }

    private static List<(
        Guid AllocId,
        Guid TxId,
        Guid ItemId,
        decimal RemainingAmount
    )> BuildNetAssociateMap(IReadOnlyList<UsageLedgerAllocationRow> allocations)
    {
        var reversedById = allocations
            .Where(a =>
                string.Equals(a.Kind, "ReverseAssociation", StringComparison.Ordinal)
                && a.ReversesId.HasValue
            )
            .GroupBy(a => a.ReversesId!.Value)
            .ToDictionary(g => g.Key, g => g.Sum(x => Math.Abs(x.ConsumedDelta)));

        var result = new List<(Guid, Guid, Guid, decimal)>();
        foreach (var alloc in allocations)
        {
            if (!string.Equals(alloc.Kind, "Associate", StringComparison.Ordinal))
            {
                continue;
            }

            var reversed = reversedById.GetValueOrDefault(alloc.Id);
            var remaining = Math.Max(0m, alloc.ConsumedDelta - reversed);
            if (remaining > 0m)
            {
                result.Add((alloc.Id, alloc.TransactionId, alloc.InventoryItemId, remaining));
            }
        }

        return result;
    }

    private static CommandError? ValidateMergedRevisionConstraints(
        decimal? extractPercent,
        string? extractBasis,
        decimal? concentrationPercent,
        string? concentrationBasis
    )
    {
        if (extractPercent.HasValue && string.IsNullOrWhiteSpace(extractBasis))
        {
            return new CommandError(CommandFailureKind.InvalidRequest, "ExtractBasis");
        }

        if (concentrationPercent.HasValue && string.IsNullOrWhiteSpace(concentrationBasis))
        {
            return new CommandError(CommandFailureKind.InvalidRequest, "ConcentrationBasis");
        }

        return null;
    }

    private static IReadOnlyList<BrewSessionUsageWarning> BuildUsageWarnings(
        InventoryItemRow? package,
        string? effectiveKind,
        decimal? effectiveAlphaAcid,
        DateOnly todayUtc
    )
    {
        var warnings = new List<BrewSessionUsageWarning>();
        if (package is not null)
        {
            if (package.BestBefore.HasValue && package.BestBefore.Value < todayUtc)
            {
                warnings.Add(
                    new BrewSessionUsageWarning(
                        "ExpiredPackage",
                        $"Package '{package.OriginalName}' expired on {package.BestBefore.Value:yyyy-MM-dd}.",
                        package.Id
                    )
                );
            }

            if (package.CanonicalIngredientId is null)
            {
                warnings.Add(
                    new BrewSessionUsageWarning(
                        "UnmappedCanonical",
                        $"Package '{package.OriginalName}' is not mapped to a canonical ingredient.",
                        package.Id
                    )
                );
            }
        }

        if (
            string.Equals(effectiveKind, "Hop", StringComparison.Ordinal)
            && !effectiveAlphaAcid.HasValue
        )
        {
            warnings.Add(
                new BrewSessionUsageWarning(
                    "UnknownHopAlphaAcid",
                    "Alpha acid percentage is unknown; bitterness (IBU) calculations will be incomplete."
                )
            );
        }

        return warnings;
    }

    private static BrewIngredientUsageOperationResult CreateShortageResult(
        BrewSessionRow session,
        InventoryItemRow package,
        decimal requestedAmount,
        decimal availableAmount,
        IReadOnlyList<BrewSessionUsageWarning> warnings
    ) =>
        new(
            BrewIngredientUsageOperationStatus.InsufficientPhysicalStock,
            OperationId: null,
            BrewSessionId: session.Id,
            SessionStatus: session.Status,
            SessionConcurrencyVersion: session.ConcurrencyVersion,
            Usage: null,
            VoidedUsageId: null,
            InventoryItemId: package.Id,
            PackageConcurrencyVersion: package.ConcurrencyVersion,
            RemainingPackageAmount: package.CurrentAmount,
            StockDeltaAmount: null,
            Unit: package.InitialUnit,
            MissingPhysicalAmount: requestedAmount - availableAmount,
            AvailablePhysicalAmount: availableAmount,
            RequiresTerminalSessionConfirmation: false,
            RequiresCrossPlanConfirmation: false,
            RequiresAssociationConfirmation: false,
            RequiresTargetPlanClarification: false,
            ProposedAffectedPlanId: null,
            AffectedPlans: [],
            AssociationPreview: null,
            Warnings: warnings,
            CommittedAt: null,
            WasReplayed: false
        );

    private static BrewIngredientUsageOperationResult CreateGateResult(
        BrewIngredientUsageOperationStatus status,
        BrewSessionRow session,
        InventoryItemRow? package,
        string unit,
        bool requiresTerminalConfirmation = false,
        bool requiresCrossPlanConfirmation = false,
        bool requiresAssociationConfirmation = false,
        bool requiresTargetPlanClarification = false,
        Guid? proposedAffectedPlanId = null,
        IReadOnlyList<AffectedBrewPlanImpact>? affectedPlans = null,
        StandaloneTransactionAssociationPreview? associationPreview = null,
        IReadOnlyList<BrewSessionUsageWarning>? warnings = null,
        bool requiresSiblingConfirmation = false,
        BrewUsageReservationPreview? reservationImpactPreview = null,
        BrewUsageTargetPlanClarification? targetPlanClarification = null
    ) =>
        new(
            status,
            OperationId: null,
            BrewSessionId: session.Id,
            SessionStatus: session.Status,
            SessionConcurrencyVersion: session.ConcurrencyVersion,
            Usage: null,
            VoidedUsageId: null,
            InventoryItemId: package?.Id,
            PackageConcurrencyVersion: package?.ConcurrencyVersion,
            RemainingPackageAmount: package?.CurrentAmount,
            StockDeltaAmount: null,
            Unit: unit,
            MissingPhysicalAmount: null,
            AvailablePhysicalAmount: null,
            RequiresTerminalSessionConfirmation: requiresTerminalConfirmation,
            RequiresCrossPlanConfirmation: requiresCrossPlanConfirmation,
            RequiresAssociationConfirmation: requiresAssociationConfirmation,
            RequiresTargetPlanClarification: requiresTargetPlanClarification,
            ProposedAffectedPlanId: proposedAffectedPlanId,
            AffectedPlans: affectedPlans ?? [],
            AssociationPreview: associationPreview,
            Warnings: warnings ?? [],
            CommittedAt: null,
            WasReplayed: false,
            PlanIngredientChoices: null,
            RequiresSiblingConfirmation: requiresSiblingConfirmation,
            ReservationImpactPreview: reservationImpactPreview,
            TargetPlanClarification: targetPlanClarification
        );

    private static BrewSessionActualIngredient MapActualIngredient(
        BrewIngredientUsageRow usage,
        BrewUsageRevisionRow revision
    ) =>
        new(
            usage.Id,
            revision.Id,
            revision.RevisionNumber,
            usage.PlanIngredientId,
            usage.InventoryItemId,
            usage.StockMode,
            revision.OriginalName,
            revision.CanonicalAtUseId,
            revision.Amount,
            revision.Unit,
            revision.IngredientKind,
            revision.ManufacturerName,
            revision.CountryOfOrigin,
            revision.Form,
            revision.CropYear,
            revision.AlphaAcidPercent,
            revision.ColorEbc,
            revision.ExtractPercent,
            revision.ExtractBasis,
            revision.MoisturePercent,
            revision.ConcentrationPercent,
            revision.ConcentrationBasis,
            revision.DensityGPerMl,
            revision.GrainState,
            revision.OccurredAt,
            revision.CreatedAt,
            revision.Notes
        );

    private static DomainOperationRow CreateCommittedOperationRow(
        Guid operationId,
        Guid ownerId,
        string kind,
        string idempotencyKey,
        string requestHash,
        DateTimeOffset committedAt,
        Guid targetPlanId,
        Guid targetSessionId
    ) =>
        new()
        {
            Id = operationId,
            UserId = ownerId,
            Kind = kind,
            IdempotencyKey = idempotencyKey,
            RequestHash = requestHash,
            Status = InventoryOperationPersistence.OperationStatusCommitted,
            TargetPlanId = targetPlanId,
            TargetSessionId = targetSessionId,
            CommittedAt = committedAt,
            CreatedAt = committedAt,
            UpdatedAt = committedAt,
            ConcurrencyVersion = 1L,
        };

    private static DomainAuditRow CreateAuditRow(
        Guid ownerId,
        Guid operationId,
        Guid sessionId,
        string action,
        DateTimeOffset createdAt,
        JsonDocument details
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
            CreatedAt = createdAt,
        };

    private async Task<bool> VerifySessionNotStaleAsync(
        Guid ownerId,
        BrewSessionRow session,
        CancellationToken cancellationToken
    )
    {
        var entry = this.dbContext.Entry(session);
        if (entry.State == EntityState.Detached)
        {
            return true;
        }

        if (entry.State != EntityState.Unchanged)
        {
            return false;
        }

        var fresh = await this
            .unitOfWork.GetTable<BrewSessionRow>()
            .AsNoTracking()
            .Where(s => s.UserId == ownerId && s.Id == session.Id)
            .Select(s => new
            {
                s.BrewPlanId,
                s.PlanRevisionId,
                s.Status,
                s.ArchivedAt,
                s.ConcurrencyVersion,
            })
            .SingleOrDefaultAsync(cancellationToken);

        return fresh is not null
            && !fresh.ArchivedAt.HasValue
            && fresh.BrewPlanId == session.BrewPlanId
            && fresh.PlanRevisionId == session.PlanRevisionId
            && string.Equals(fresh.Status, session.Status, StringComparison.Ordinal)
            && fresh.ConcurrencyVersion == session.ConcurrencyVersion
            && fresh.ConcurrencyVersion < long.MaxValue;
    }

    private async Task<bool> VerifyPackageNotStaleAsync(
        Guid ownerId,
        InventoryItemRow package,
        CancellationToken cancellationToken
    )
    {
        var entry = this.dbContext.Entry(package);
        if (entry.State == EntityState.Detached)
        {
            return true;
        }

        if (entry.State != EntityState.Unchanged)
        {
            return false;
        }

        var fresh = await this
            .unitOfWork.GetTable<InventoryItemRow>()
            .AsNoTracking()
            .Where(i => i.UserId == ownerId && i.Id == package.Id)
            .Select(i => new
            {
                i.CanonicalIngredientId,
                i.InitialUnit,
                i.CurrentAmount,
                i.ArchivedAt,
                i.ConcurrencyVersion,
            })
            .SingleOrDefaultAsync(cancellationToken);

        return fresh is not null
            && !fresh.ArchivedAt.HasValue
            && fresh.CanonicalIngredientId == package.CanonicalIngredientId
            && string.Equals(fresh.InitialUnit, package.InitialUnit, StringComparison.Ordinal)
            && fresh.CurrentAmount == package.CurrentAmount
            && fresh.ConcurrencyVersion == package.ConcurrencyVersion
            && fresh.ConcurrencyVersion < long.MaxValue;
    }

    private void MarkUpdatedAtModified(object entity)
    {
        var entry = this.dbContext.Entry(entity);
        if (entry.State != EntityState.Detached)
        {
            entry.Property("UpdatedAt").IsModified = true;
        }
    }
}
