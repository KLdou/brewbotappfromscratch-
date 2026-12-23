using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.BrewSessions.Models.Commands;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed partial class BrewSessionUsageWriteRepository
{
    public async Task<
        CommandResult<BrewIngredientUsageOperationResult>
    > CorrectIngredientUsageAsync(
        Guid ownerId,
        PreparedCorrectBrewIngredientUsage command,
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

        var (replayResult, earlyError) = await this.TryBeginIdempotentOperationAsync(
            ownerId,
            command.IdempotencyKey,
            correctUsageOperationKind,
            command.RequestHash,
            command.ExpectedSessionConcurrencyVersion,
            correctUsageAuditAction,
            acquireStockLock: true,
            acquirePlanLock: true,
            transaction,
            cancellationToken
        );
        if (replayResult is not null)
        {
            return replayResult;
        }

        if (earlyError is not null)
        {
            return CommandResult<BrewIngredientUsageOperationResult>.Failure(earlyError);
        }

        var (sessionRow, sessionError) = await this.LoadOwnedSessionForUsageMutationAsync(
            ownerId,
            command.BrewSessionId,
            command.ExpectedSessionConcurrencyVersion,
            cancellationToken
        );
        if (sessionError is not null)
        {
            return await RollbackCleanAndFailAsync(transaction, sessionError, cancellationToken);
        }

        var session = sessionRow!;
        var usage = await this
            .unitOfWork.GetTable<BrewIngredientUsageRow>()
            .SingleOrDefaultAsync(
                u =>
                    u.UserId == ownerId && u.BrewSessionId == session.Id && u.Id == command.UsageId,
                cancellationToken
            );
        if (usage is null)
        {
            return await RollbackCleanAndFailAsync(
                transaction,
                new CommandError(CommandFailureKind.NotFound, "UsageId"),
                cancellationToken
            );
        }

        if (
            command.ExpectedUsageConcurrencyVersion.HasValue
            && (
                usage.ConcurrencyVersion == long.MaxValue
                || usage.ConcurrencyVersion != command.ExpectedUsageConcurrencyVersion.Value
            )
        )
        {
            return await RollbackCleanAndFailAsync(
                transaction,
                new CommandError(CommandFailureKind.Conflict, "ExpectedUsageConcurrencyVersion"),
                cancellationToken
            );
        }

        if (usage.ConcurrencyVersion == long.MaxValue)
        {
            return await RollbackCleanAndFailAsync(
                transaction,
                new CommandError(CommandFailureKind.Conflict, "ExpectedUsageConcurrencyVersion"),
                cancellationToken
            );
        }

        var revisions = await this
            .unitOfWork.GetTable<BrewUsageRevisionRow>()
            .AsNoTracking()
            .Where(r =>
                r.UserId == ownerId && r.BrewSessionId == session.Id && r.UsageId == usage.Id
            )
            .OrderBy(r => r.RevisionNumber)
            .ToListAsync(cancellationToken);

        if (revisions.Count == 0 || usage.CurrentRevisionId is null)
        {
            return await RollbackCleanAndFailAsync(
                transaction,
                new CommandError(CommandFailureKind.InvalidData, "UsageId"),
                cancellationToken
            );
        }

        var currentRev = revisions.SingleOrDefault(r => r.Id == usage.CurrentRevisionId.Value);
        if (currentRev is null)
        {
            return await RollbackCleanAndFailAsync(
                transaction,
                new CommandError(CommandFailureKind.InvalidData, "CurrentRevisionId"),
                cancellationToken
            );
        }

        if (currentRev.IsVoid)
        {
            return await RollbackCleanAndFailAsync(
                transaction,
                new CommandError(CommandFailureKind.Conflict, "Status"),
                cancellationToken
            );
        }

        if (
            command.PlanIngredientId.IsSpecified
            && command.PlanIngredientId.Value.HasValue
            && !await this.PlanIngredientExistsAsync(
                ownerId,
                session.BrewPlanId,
                session.PlanRevisionId,
                command.PlanIngredientId.Value.Value,
                cancellationToken
            )
        )
        {
            return await RollbackCleanAndFailAsync(
                transaction,
                new CommandError(CommandFailureKind.NotFound, "PlanIngredientId"),
                cancellationToken
            );
        }

        var targetAmount = command.NewAmount ?? currentRev.Amount;
        if (
            !command.VoidUsage
            && string.Equals(currentRev.Unit, "each", StringComparison.Ordinal)
            && decimal.Truncate(targetAmount) != targetAmount
        )
        {
            return await RollbackCleanAndFailAsync(
                transaction,
                new CommandError(CommandFailureKind.InvalidRequest, "NewAmount"),
                cancellationToken
            );
        }

        var now = InventoryAuditJson.TruncateToUtcMicroseconds(this.timeProvider.GetUtcNow());
        var isTracked = string.Equals(usage.StockMode, stockModeTracked, StringComparison.Ordinal);

        InventoryItemRow? oldPackage = null;
        if (usage.InventoryItemId.HasValue)
        {
            var (loadedPkg, pkgError) = await this.LoadOwnedPackageForUsageAsync(
                ownerId,
                usage.InventoryItemId.Value,
                command.ExpectedPackageConcurrencyVersion,
                "InventoryItemId",
                "ExpectedPackageConcurrencyVersion",
                cancellationToken
            );
            if (pkgError is not null)
            {
                return await RollbackCleanAndFailAsync(transaction, pkgError, cancellationToken);
            }

            oldPackage = loadedPkg!;
        }
        else if (command.ExpectedPackageConcurrencyVersion.HasValue)
        {
            return await RollbackCleanAndFailAsync(
                transaction,
                new CommandError(
                    CommandFailureKind.InvalidRequest,
                    "ExpectedPackageConcurrencyVersion"
                ),
                cancellationToken
            );
        }

        InventoryItemRow? replacementPackage = null;
        if (command.ReplacementInventoryItemId.HasValue)
        {
            if (command.ReplacementInventoryItemId.Value == usage.InventoryItemId)
            {
                return await RollbackCleanAndFailAsync(
                    transaction,
                    new CommandError(
                        CommandFailureKind.InvalidRequest,
                        "ReplacementInventoryItemId"
                    ),
                    cancellationToken
                );
            }

            var (loadedRep, repError) = await this.LoadOwnedPackageForUsageAsync(
                ownerId,
                command.ReplacementInventoryItemId.Value,
                command.ExpectedReplacementPackageConcurrencyVersion,
                "ReplacementInventoryItemId",
                "ExpectedReplacementPackageConcurrencyVersion",
                cancellationToken
            );
            if (repError is not null)
            {
                return await RollbackCleanAndFailAsync(transaction, repError, cancellationToken);
            }

            replacementPackage = loadedRep!;
            if (
                !string.Equals(
                    replacementPackage.InitialUnit,
                    currentRev.Unit,
                    StringComparison.Ordinal
                )
            )
            {
                return await RollbackCleanAndFailAsync(
                    transaction,
                    new CommandError(
                        CommandFailureKind.InvalidRequest,
                        "ReplacementInventoryItemId"
                    ),
                    cancellationToken
                );
            }
        }

        // Terminal session confirmation gate (Completed / Cancelled)
        if (IsTerminalSessionStatus(session.Status) && !command.ConfirmTerminalSessionMutation)
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return CommandResult<BrewIngredientUsageOperationResult>.Success(
                CreateGateResult(
                    BrewIngredientUsageOperationStatus.ConfirmationRequired,
                    session,
                    replacementPackage ?? oldPackage,
                    currentRev.Unit,
                    requiresTerminalConfirmation: true
                )
            );
        }

        var allocations = await this
            .unitOfWork.GetTable<UsageLedgerAllocationRow>()
            .AsNoTracking()
            .Where(a => a.UserId == ownerId && a.UsageId == usage.Id)
            .OrderBy(a => a.CreatedAt)
            .ThenBy(a => a.Id)
            .ToListAsync(cancellationToken);

        // Compute net StockEffect and net Associate per allocation
        var netStockEffect = allocations
            .Where(a => string.Equals(a.Kind, "StockEffect", StringComparison.Ordinal))
            .Sum(a => a.ConsumedDelta);
        var lastStockEffectTxId = allocations
            .Where(a => string.Equals(a.Kind, "StockEffect", StringComparison.Ordinal))
            .Select(a => (Guid?)a.TransactionId)
            .LastOrDefault();

        var associateNetById = BuildNetAssociateMap(allocations);

        // Check physical stock & cross-plan impact BEFORE any writes
        BrewSessionReservationImpactCalculator.ReservationImpactPlan? increaseImpactPlan = null;
        if (replacementPackage is not null)
        {
            if (replacementPackage.CurrentAmount < targetAmount)
            {
                await transaction.RollbackCleanAsync(cancellationToken);
                return CommandResult<BrewIngredientUsageOperationResult>.Success(
                    CreateShortageResult(
                        session,
                        replacementPackage,
                        targetAmount,
                        replacementPackage.CurrentAmount,
                        []
                    )
                );
            }

            var repResultingAmount = replacementPackage.CurrentAmount - targetAmount;
            increaseImpactPlan = await this.ComputeDeductionImpactPlanAsync(
                ownerId,
                session.BrewPlanId,
                session.PlanRevisionId,
                IsTerminalSessionStatus(session.Status),
                command.PlanIngredientId.IsSpecified
                    ? command.PlanIngredientId.Value
                    : usage.PlanIngredientId,
                replacementPackage,
                replacementPackage.CurrentAmount,
                repResultingAmount,
                command.TargetAffectedPlanId,
                cancellationToken
            );

            if (
                increaseImpactPlan.RequiresCrossPlanConfirmation
                && !command.ConfirmCrossPlanReservationImpact
            )
            {
                await transaction.RollbackCleanAsync(cancellationToken);
                return CommandResult<BrewIngredientUsageOperationResult>.Success(
                    CreateGateResult(
                        BrewIngredientUsageOperationStatus.ConfirmationRequired,
                        session,
                        replacementPackage,
                        replacementPackage.InitialUnit,
                        requiresCrossPlanConfirmation: true,
                        requiresTargetPlanClarification: increaseImpactPlan.RequiresTargetPlanClarification,
                        proposedAffectedPlanId: increaseImpactPlan.ProposedAffectedPlanId,
                        affectedPlans: increaseImpactPlan.AffectedPlans
                    )
                );
            }
        }
        else if (!command.VoidUsage && targetAmount > currentRev.Amount && isTracked)
        {
            var pkg = oldPackage!;
            var addDelta = targetAmount - currentRev.Amount;
            if (pkg.CurrentAmount < addDelta)
            {
                await transaction.RollbackCleanAsync(cancellationToken);
                return CommandResult<BrewIngredientUsageOperationResult>.Success(
                    CreateShortageResult(session, pkg, addDelta, pkg.CurrentAmount, [])
                );
            }

            var pkgResulting = pkg.CurrentAmount - addDelta;
            increaseImpactPlan = await this.ComputeDeductionImpactPlanAsync(
                ownerId,
                session.BrewPlanId,
                session.PlanRevisionId,
                IsTerminalSessionStatus(session.Status),
                command.PlanIngredientId.IsSpecified
                    ? command.PlanIngredientId.Value
                    : usage.PlanIngredientId,
                pkg,
                pkg.CurrentAmount,
                pkgResulting,
                command.TargetAffectedPlanId,
                cancellationToken
            );

            if (
                increaseImpactPlan.RequiresCrossPlanConfirmation
                && !command.ConfirmCrossPlanReservationImpact
            )
            {
                await transaction.RollbackCleanAsync(cancellationToken);
                return CommandResult<BrewIngredientUsageOperationResult>.Success(
                    CreateGateResult(
                        BrewIngredientUsageOperationStatus.ConfirmationRequired,
                        session,
                        pkg,
                        pkg.InitialUnit,
                        requiresCrossPlanConfirmation: true,
                        requiresTargetPlanClarification: increaseImpactPlan.RequiresTargetPlanClarification,
                        proposedAffectedPlanId: increaseImpactPlan.ProposedAffectedPlanId,
                        affectedPlans: increaseImpactPlan.AffectedPlans
                    )
                );
            }
        }

        // Merge revision fields and check DB constraints
        var isReplacement = replacementPackage is not null;
        var mergedOriginalName = command.OriginalName.IsSpecified
            ? command.OriginalName.Value!
            : (isReplacement ? replacementPackage!.OriginalName : currentRev.OriginalName);
        var mergedKind = command.IngredientKind.IsSpecified
            ? command.IngredientKind.Value
            : (isReplacement ? replacementPackage!.IngredientKind : currentRev.IngredientKind);
        var mergedMfg = command.ManufacturerName.IsSpecified
            ? command.ManufacturerName.Value
            : (isReplacement ? replacementPackage!.ManufacturerName : currentRev.ManufacturerName);
        var mergedCountry = command.CountryOfOrigin.IsSpecified
            ? command.CountryOfOrigin.Value
            : (isReplacement ? replacementPackage!.CountryOfOrigin : currentRev.CountryOfOrigin);
        var mergedForm = command.Form.IsSpecified
            ? command.Form.Value
            : (isReplacement ? replacementPackage!.Form : currentRev.Form);
        var mergedCropYear = command.CropYear.IsSpecified
            ? command.CropYear.Value
            : (isReplacement ? replacementPackage!.CropYear : currentRev.CropYear);
        var mergedAa = command.AlphaAcidPercent.IsSpecified
            ? command.AlphaAcidPercent.Value
            : (isReplacement ? replacementPackage!.AlphaAcidPercent : currentRev.AlphaAcidPercent);
        var mergedColor = command.ColorEbc.IsSpecified
            ? command.ColorEbc.Value
            : (isReplacement ? replacementPackage!.ColorEbc : currentRev.ColorEbc);
        var mergedExtract = command.ExtractPercent.IsSpecified
            ? command.ExtractPercent.Value
            : (isReplacement ? replacementPackage!.ExtractPercent : currentRev.ExtractPercent);
        var mergedExtractBasis = command.ExtractBasis.IsSpecified
            ? command.ExtractBasis.Value
            : (isReplacement ? replacementPackage!.ExtractBasis : currentRev.ExtractBasis);
        var mergedMoisture = command.MoisturePercent.IsSpecified
            ? command.MoisturePercent.Value
            : (isReplacement ? replacementPackage!.MoisturePercent : currentRev.MoisturePercent);
        var mergedConc = command.ConcentrationPercent.IsSpecified
            ? command.ConcentrationPercent.Value
            : (
                isReplacement
                    ? replacementPackage!.ConcentrationPercent
                    : currentRev.ConcentrationPercent
            );
        var mergedConcBasis = command.ConcentrationBasis.IsSpecified
            ? command.ConcentrationBasis.Value
            : (
                isReplacement
                    ? replacementPackage!.ConcentrationBasis
                    : currentRev.ConcentrationBasis
            );
        var mergedDensity = command.DensityGPerMl.IsSpecified
            ? command.DensityGPerMl.Value
            : (isReplacement ? replacementPackage!.DensityGPerMl : currentRev.DensityGPerMl);
        var mergedGrainState = command.GrainState.IsSpecified
            ? command.GrainState.Value
            : (isReplacement ? replacementPackage!.GrainState : currentRev.GrainState);
        var mergedOccurredAt = command.OccurredAt.IsSpecified
            ? command.OccurredAt.Value
            : currentRev.OccurredAt;
        var mergedNotes = command.Notes.IsSpecified ? command.Notes.Value : currentRev.Notes;
        var mergedPlanIngredientId = command.PlanIngredientId.IsSpecified
            ? command.PlanIngredientId.Value
            : usage.PlanIngredientId;

        if (!command.VoidUsage)
        {
            var mergedError = ValidateMergedRevisionConstraints(
                mergedExtract,
                mergedExtractBasis,
                mergedConc,
                mergedConcBasis
            );
            if (mergedError is not null)
            {
                return await RollbackCleanAndFailAsync(transaction, mergedError, cancellationToken);
            }
        }

        var operationId = Guid.NewGuid();
        this.unitOfWork.Add(
            CreateCommittedOperationRow(
                operationId,
                ownerId,
                correctUsageOperationKind,
                command.IdempotencyKey,
                command.RequestHash,
                now,
                session.BrewPlanId,
                session.Id
            )
        );

        var txLine = 0;
        var allocLine = 0;
        decimal? stockDeltaOnPrimaryPkg = null;
        long? primaryPkgNextVersion = null;
        decimal? primaryPkgRemaining = null;
        Guid? primaryPkgId = null;

        if (command.VoidUsage || replacementPackage is not null)
        {
            // Reverse full existing usage (StockEffect -> return stock; Associate -> ReverseAssociation without stock return)
            var voidRevId = Guid.NewGuid();
            this.unitOfWork.Add(
                new BrewUsageRevisionRow
                {
                    Id = voidRevId,
                    UserId = ownerId,
                    UsageId = usage.Id,
                    BrewSessionId = session.Id,
                    RevisionNumber = currentRev.RevisionNumber + 1,
                    OperationId = operationId,
                    OriginalName = currentRev.OriginalName,
                    CanonicalAtUseId = currentRev.CanonicalAtUseId,
                    Amount = 0m,
                    Unit = currentRev.Unit,
                    IngredientKind = currentRev.IngredientKind,
                    ManufacturerName = currentRev.ManufacturerName,
                    CountryOfOrigin = currentRev.CountryOfOrigin,
                    Form = currentRev.Form,
                    CropYear = currentRev.CropYear,
                    AlphaAcidPercent = currentRev.AlphaAcidPercent,
                    ColorEbc = currentRev.ColorEbc,
                    ExtractPercent = currentRev.ExtractPercent,
                    ExtractBasis = currentRev.ExtractBasis,
                    MoisturePercent = currentRev.MoisturePercent,
                    ConcentrationPercent = currentRev.ConcentrationPercent,
                    ConcentrationBasis = currentRev.ConcentrationBasis,
                    DensityGPerMl = currentRev.DensityGPerMl,
                    GrainState = currentRev.GrainState,
                    ValuationId = currentRev.ValuationId,
                    OccurredAt = currentRev.OccurredAt,
                    IsVoid = true,
                    Notes = command.Reason ?? mergedNotes,
                    CreatedAt = now,
                }
            );

            if (netStockEffect > 0m && oldPackage is not null)
            {
                var returnTxId = Guid.NewGuid();
                oldPackage.CurrentAmount += netStockEffect;
                oldPackage.UpdatedAt = now;
                this.MarkUpdatedAtModified(oldPackage);
                primaryPkgId = oldPackage.Id;
                primaryPkgNextVersion = oldPackage.ConcurrencyVersion + 1L;
                primaryPkgRemaining = oldPackage.CurrentAmount;
                stockDeltaOnPrimaryPkg = netStockEffect;

                this.unitOfWork.Add(
                    new InventoryTransactionRow
                    {
                        Id = returnTxId,
                        UserId = ownerId,
                        InventoryItemId = oldPackage.Id,
                        OperationId = operationId,
                        LineNumber = txLine++,
                        Kind = "Correction",
                        AmountDelta = netStockEffect,
                        CorrectionOfId = lastStockEffectTxId,
                        OccurredAt = mergedOccurredAt,
                        Reason =
                            command.Reason
                            ?? $"Voided brew session usage: {currentRev.OriginalName}",
                        CreatedAt = now,
                    }
                );

                this.unitOfWork.Add(
                    new UsageLedgerAllocationRow
                    {
                        Id = Guid.NewGuid(),
                        UserId = ownerId,
                        UsageId = usage.Id,
                        InventoryItemId = oldPackage.Id,
                        TransactionId = returnTxId,
                        OperationId = operationId,
                        LineNumber = allocLine++,
                        ConsumedDelta = -netStockEffect,
                        Kind = "StockEffect",
                        ReversesId = null,
                        CreatedAt = now,
                    }
                );

                await this.ReverseOwnPlanReservationIfActiveAsync(
                    ownerId,
                    session,
                    usage.PlanIngredientId,
                    netStockEffect,
                    operationId,
                    now,
                    cancellationToken
                );
            }

            foreach (var (assocAllocId, assocTxId, assocItemId, remainingAssoc) in associateNetById)
            {
                if (remainingAssoc <= 0m)
                {
                    continue;
                }

                this.unitOfWork.Add(
                    new UsageLedgerAllocationRow
                    {
                        Id = Guid.NewGuid(),
                        UserId = ownerId,
                        UsageId = usage.Id,
                        InventoryItemId = assocItemId,
                        TransactionId = assocTxId,
                        OperationId = operationId,
                        LineNumber = allocLine++,
                        ConsumedDelta = -remainingAssoc,
                        Kind = "ReverseAssociation",
                        ReversesId = assocAllocId,
                        CreatedAt = now,
                    }
                );
            }

            if (replacementPackage is null)
            {
                session.UpdatedAt = now;
                var voidSessionNextVersion = this.AdvanceSessionRowVersion(
                    session,
                    command.ExpectedSessionConcurrencyVersion
                );

                this.unitOfWork.Add(
                    new BrewEventRow
                    {
                        Id = Guid.NewGuid(),
                        UserId = ownerId,
                        BrewSessionId = session.Id,
                        OperationId = operationId,
                        Kind = "IngredientUsageVoided",
                        OccurredAt = mergedOccurredAt,
                        Description = $"Voided usage of '{currentRev.OriginalName}'.",
                        StepId = null,
                        UsageId = usage.Id,
                        MeasurementId = null,
                        Metadata = null,
                        CreatedAt = now,
                    }
                );

                var voidResult = new BrewIngredientUsageOperationResult(
                    BrewIngredientUsageOperationStatus.Committed,
                    operationId,
                    session.Id,
                    session.Status,
                    voidSessionNextVersion,
                    Usage: null,
                    VoidedUsageId: usage.Id,
                    InventoryItemId: primaryPkgId ?? usage.InventoryItemId,
                    PackageConcurrencyVersion: primaryPkgNextVersion,
                    RemainingPackageAmount: primaryPkgRemaining,
                    StockDeltaAmount: stockDeltaOnPrimaryPkg,
                    Unit: currentRev.Unit,
                    MissingPhysicalAmount: null,
                    AvailablePhysicalAmount: null,
                    RequiresTerminalSessionConfirmation: false,
                    RequiresCrossPlanConfirmation: false,
                    RequiresAssociationConfirmation: false,
                    RequiresTargetPlanClarification: false,
                    ProposedAffectedPlanId: null,
                    AffectedPlans: [],
                    AssociationPreview: null,
                    Warnings: [],
                    CommittedAt: now,
                    WasReplayed: false
                );

                using var voidAudit = BrewSessionUsageAuditSnapshots.CreateOperationAudit(
                    voidResult
                );
                this.unitOfWork.Add(
                    CreateAuditRow(
                        ownerId,
                        operationId,
                        session.Id,
                        correctUsageAuditAction,
                        now,
                        voidAudit
                    )
                );

                await this.unitOfWork.SaveChangesAsync(cancellationToken);
                usage.CurrentRevisionId = voidRevId;
                usage.UpdatedAt = now;
                this.MarkUpdatedAtModified(usage);
                await this.unitOfWork.SaveChangesAsync(cancellationToken);

                var voidRecalcResult =
                    await this.actualResultAutoRecalculator.ApplyAfterDomainFlushAsync(
                        session,
                        new BrewActualResultWriteContext(
                            ownerId,
                            session.Id,
                            voidSessionNextVersion,
                            now
                        ),
                        cancellationToken
                    );
                if (!voidRecalcResult.IsSuccess)
                {
                    return CommandResult<BrewIngredientUsageOperationResult>.Failure(
                        voidRecalcResult.Error
                            ?? new CommandError(CommandFailureKind.InvalidData, "Calculation")
                    );
                }

                await transaction.CommitAsync(cancellationToken);
                return CommandResult<BrewIngredientUsageOperationResult>.Success(voidResult);
            }

            // Package swap: create new usage on replacementPackage in the same transaction
            var repPkg = replacementPackage;
            var newUsageId = Guid.NewGuid();
            var newRevId = Guid.NewGuid();
            var repValuationId = await this.LoadLatestValuationIdAsync(
                ownerId,
                repPkg.Id,
                cancellationToken
            );

            var newUsageRow = new BrewIngredientUsageRow
            {
                Id = newUsageId,
                UserId = ownerId,
                BrewSessionId = session.Id,
                BrewPlanId = session.BrewPlanId,
                PlanIngredientId = mergedPlanIngredientId,
                InventoryItemId = repPkg.Id,
                CanonicalIngredientId = repPkg.CanonicalIngredientId,
                StockMode = stockModeTracked,
                CurrentRevisionId = null,
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
                PlanRevisionId = session.PlanRevisionId,
            };
            this.unitOfWork.Add(newUsageRow);

            var newRevRow = new BrewUsageRevisionRow
            {
                Id = newRevId,
                UserId = ownerId,
                UsageId = newUsageId,
                BrewSessionId = session.Id,
                RevisionNumber = 1,
                OperationId = operationId,
                OriginalName = mergedOriginalName,
                CanonicalAtUseId = repPkg.CanonicalIngredientId,
                Amount = targetAmount,
                Unit = repPkg.InitialUnit,
                IngredientKind = mergedKind,
                ManufacturerName = mergedMfg,
                CountryOfOrigin = mergedCountry,
                Form = mergedForm,
                CropYear = mergedCropYear,
                AlphaAcidPercent = mergedAa,
                ColorEbc = mergedColor,
                ExtractPercent = mergedExtract,
                ExtractBasis = mergedExtractBasis,
                MoisturePercent = mergedMoisture,
                ConcentrationPercent = mergedConc,
                ConcentrationBasis = mergedConcBasis,
                DensityGPerMl = mergedDensity,
                GrainState = mergedGrainState,
                ValuationId = repValuationId,
                OccurredAt = mergedOccurredAt,
                IsVoid = false,
                Notes = mergedNotes,
                CreatedAt = now,
            };
            this.unitOfWork.Add(newRevRow);

            var repTxId = Guid.NewGuid();
            repPkg.CurrentAmount -= targetAmount;
            repPkg.UpdatedAt = now;
            this.MarkUpdatedAtModified(repPkg);

            this.unitOfWork.Add(
                new InventoryTransactionRow
                {
                    Id = repTxId,
                    UserId = ownerId,
                    InventoryItemId = repPkg.Id,
                    OperationId = operationId,
                    LineNumber = txLine++,
                    Kind = "BrewUsage",
                    AmountDelta = -targetAmount,
                    CorrectionOfId = null,
                    OccurredAt = mergedOccurredAt,
                    Reason = command.Reason ?? $"Replaced package for usage: {mergedOriginalName}",
                    CreatedAt = now,
                }
            );

            this.unitOfWork.Add(
                new UsageLedgerAllocationRow
                {
                    Id = Guid.NewGuid(),
                    UserId = ownerId,
                    UsageId = newUsageId,
                    InventoryItemId = repPkg.Id,
                    TransactionId = repTxId,
                    OperationId = operationId,
                    LineNumber = allocLine++,
                    ConsumedDelta = targetAmount,
                    Kind = "StockEffect",
                    ReversesId = null,
                    CreatedAt = now,
                }
            );

            if (increaseImpactPlan is not null)
            {
                await this.ApplyReservationImpactPlanAsync(
                    ownerId,
                    operationId,
                    increaseImpactPlan,
                    now,
                    cancellationToken
                );
            }

            session.UpdatedAt = now;
            var swapSessionNextVersion = this.AdvanceSessionRowVersion(
                session,
                command.ExpectedSessionConcurrencyVersion
            );

            this.unitOfWork.Add(
                new BrewEventRow
                {
                    Id = Guid.NewGuid(),
                    UserId = ownerId,
                    BrewSessionId = session.Id,
                    OperationId = operationId,
                    Kind = "IngredientUsagePackageReplaced",
                    OccurredAt = mergedOccurredAt,
                    Description =
                        $"Replaced package for '{mergedOriginalName}' ({targetAmount} {repPkg.InitialUnit}).",
                    StepId = null,
                    UsageId = newUsageId,
                    MeasurementId = null,
                    Metadata = null,
                    CreatedAt = now,
                }
            );

            var swapWarnings = BuildUsageWarnings(
                repPkg,
                mergedKind,
                mergedAa,
                DateOnly.FromDateTime(now.UtcDateTime)
            );
            var swapResult = new BrewIngredientUsageOperationResult(
                BrewIngredientUsageOperationStatus.Committed,
                operationId,
                session.Id,
                session.Status,
                swapSessionNextVersion,
                Usage: MapActualIngredient(newUsageRow, newRevRow),
                VoidedUsageId: usage.Id,
                InventoryItemId: repPkg.Id,
                PackageConcurrencyVersion: repPkg.ConcurrencyVersion + 1L,
                RemainingPackageAmount: repPkg.CurrentAmount,
                StockDeltaAmount: -targetAmount,
                Unit: repPkg.InitialUnit,
                MissingPhysicalAmount: null,
                AvailablePhysicalAmount: null,
                RequiresTerminalSessionConfirmation: false,
                RequiresCrossPlanConfirmation: false,
                RequiresAssociationConfirmation: false,
                RequiresTargetPlanClarification: false,
                ProposedAffectedPlanId: increaseImpactPlan?.ProposedAffectedPlanId,
                AffectedPlans: increaseImpactPlan?.AffectedPlans ?? [],
                AssociationPreview: null,
                Warnings: swapWarnings,
                CommittedAt: now,
                WasReplayed: false
            );

            using var swapAudit = BrewSessionUsageAuditSnapshots.CreateOperationAudit(swapResult);
            this.unitOfWork.Add(
                CreateAuditRow(
                    ownerId,
                    operationId,
                    session.Id,
                    correctUsageAuditAction,
                    now,
                    swapAudit
                )
            );

            await this.unitOfWork.SaveChangesAsync(cancellationToken);
            usage.CurrentRevisionId = voidRevId;
            usage.UpdatedAt = now;
            this.MarkUpdatedAtModified(usage);
            await this.unitOfWork.SaveChangesAsync(cancellationToken);

            newUsageRow.CurrentRevisionId = newRevRow.Id;
            using (this.dbContext.SuppressConcurrencyVersionAdvance())
            {
                await this.unitOfWork.SaveChangesAsync(cancellationToken);
            }

            var swapRecalcResult =
                await this.actualResultAutoRecalculator.ApplyAfterDomainFlushAsync(
                    session,
                    new BrewActualResultWriteContext(
                        ownerId,
                        session.Id,
                        swapSessionNextVersion,
                        now
                    ),
                    cancellationToken
                );
            if (!swapRecalcResult.IsSuccess)
            {
                return CommandResult<BrewIngredientUsageOperationResult>.Failure(
                    swapRecalcResult.Error
                        ?? new CommandError(CommandFailureKind.InvalidData, "Calculation")
                );
            }

            await transaction.CommitAsync(cancellationToken);
            return CommandResult<BrewIngredientUsageOperationResult>.Success(swapResult);
        }

        // Standard amount / metadata revision on existing usage
        var deltaAmount = targetAmount - currentRev.Amount;
        if (deltaAmount > 0m && isTracked)
        {
            var pkg = oldPackage!;
            var txId = Guid.NewGuid();
            pkg.CurrentAmount -= deltaAmount;
            pkg.UpdatedAt = now;
            this.MarkUpdatedAtModified(pkg);
            primaryPkgId = pkg.Id;
            primaryPkgNextVersion = pkg.ConcurrencyVersion + 1L;
            primaryPkgRemaining = pkg.CurrentAmount;
            stockDeltaOnPrimaryPkg = -deltaAmount;

            this.unitOfWork.Add(
                new InventoryTransactionRow
                {
                    Id = txId,
                    UserId = ownerId,
                    InventoryItemId = pkg.Id,
                    OperationId = operationId,
                    LineNumber = txLine++,
                    Kind = "Correction",
                    AmountDelta = -deltaAmount,
                    CorrectionOfId = lastStockEffectTxId,
                    OccurredAt = mergedOccurredAt,
                    Reason =
                        command.Reason ?? $"Increased brew session usage: {mergedOriginalName}",
                    CreatedAt = now,
                }
            );

            this.unitOfWork.Add(
                new UsageLedgerAllocationRow
                {
                    Id = Guid.NewGuid(),
                    UserId = ownerId,
                    UsageId = usage.Id,
                    InventoryItemId = pkg.Id,
                    TransactionId = txId,
                    OperationId = operationId,
                    LineNumber = allocLine++,
                    ConsumedDelta = deltaAmount,
                    Kind = "StockEffect",
                    ReversesId = null,
                    CreatedAt = now,
                }
            );

            if (increaseImpactPlan is not null)
            {
                await this.ApplyReservationImpactPlanAsync(
                    ownerId,
                    operationId,
                    increaseImpactPlan,
                    now,
                    cancellationToken
                );
            }
        }
        else if (deltaAmount < 0m && oldPackage is not null)
        {
            var returnRemaining = -deltaAmount;
            var stockReturn = Math.Min(netStockEffect, returnRemaining);
            if (stockReturn > 0m)
            {
                var pkg = oldPackage;
                var txId = Guid.NewGuid();
                pkg.CurrentAmount += stockReturn;
                pkg.UpdatedAt = now;
                this.MarkUpdatedAtModified(pkg);
                primaryPkgId = pkg.Id;
                primaryPkgNextVersion = pkg.ConcurrencyVersion + 1L;
                primaryPkgRemaining = pkg.CurrentAmount;
                stockDeltaOnPrimaryPkg = stockReturn;

                this.unitOfWork.Add(
                    new InventoryTransactionRow
                    {
                        Id = txId,
                        UserId = ownerId,
                        InventoryItemId = pkg.Id,
                        OperationId = operationId,
                        LineNumber = txLine++,
                        Kind = "Correction",
                        AmountDelta = stockReturn,
                        CorrectionOfId = lastStockEffectTxId,
                        OccurredAt = mergedOccurredAt,
                        Reason =
                            command.Reason ?? $"Reduced brew session usage: {mergedOriginalName}",
                        CreatedAt = now,
                    }
                );

                this.unitOfWork.Add(
                    new UsageLedgerAllocationRow
                    {
                        Id = Guid.NewGuid(),
                        UserId = ownerId,
                        UsageId = usage.Id,
                        InventoryItemId = pkg.Id,
                        TransactionId = txId,
                        OperationId = operationId,
                        LineNumber = allocLine++,
                        ConsumedDelta = -stockReturn,
                        Kind = "StockEffect",
                        ReversesId = null,
                        CreatedAt = now,
                    }
                );

                await this.ReverseOwnPlanReservationIfActiveAsync(
                    ownerId,
                    session,
                    mergedPlanIngredientId,
                    stockReturn,
                    operationId,
                    now,
                    cancellationToken
                );

                returnRemaining -= stockReturn;
            }

            if (returnRemaining > 0m)
            {
                foreach (
                    var (assocAllocId, assocTxId, assocItemId, remainingAssoc) in associateNetById
                )
                {
                    if (returnRemaining <= 0m)
                    {
                        break;
                    }

                    if (remainingAssoc <= 0m)
                    {
                        continue;
                    }

                    var reverseAmt = Math.Min(remainingAssoc, returnRemaining);
                    this.unitOfWork.Add(
                        new UsageLedgerAllocationRow
                        {
                            Id = Guid.NewGuid(),
                            UserId = ownerId,
                            UsageId = usage.Id,
                            InventoryItemId = assocItemId,
                            TransactionId = assocTxId,
                            OperationId = operationId,
                            LineNumber = allocLine++,
                            ConsumedDelta = -reverseAmt,
                            Kind = "ReverseAssociation",
                            ReversesId = assocAllocId,
                            CreatedAt = now,
                        }
                    );
                    returnRemaining -= reverseAmt;
                }
            }
        }

        var nextRevId = Guid.NewGuid();
        var nextRevRow = new BrewUsageRevisionRow
        {
            Id = nextRevId,
            UserId = ownerId,
            UsageId = usage.Id,
            BrewSessionId = session.Id,
            RevisionNumber = currentRev.RevisionNumber + 1,
            OperationId = operationId,
            OriginalName = mergedOriginalName,
            CanonicalAtUseId = currentRev.CanonicalAtUseId,
            Amount = targetAmount,
            Unit = currentRev.Unit,
            IngredientKind = mergedKind,
            ManufacturerName = mergedMfg,
            CountryOfOrigin = mergedCountry,
            Form = mergedForm,
            CropYear = mergedCropYear,
            AlphaAcidPercent = mergedAa,
            ColorEbc = mergedColor,
            ExtractPercent = mergedExtract,
            ExtractBasis = mergedExtractBasis,
            MoisturePercent = mergedMoisture,
            ConcentrationPercent = mergedConc,
            ConcentrationBasis = mergedConcBasis,
            DensityGPerMl = mergedDensity,
            GrainState = mergedGrainState,
            ValuationId = currentRev.ValuationId,
            OccurredAt = mergedOccurredAt,
            IsVoid = false,
            Notes = mergedNotes,
            CreatedAt = now,
        };
        this.unitOfWork.Add(nextRevRow);

        session.UpdatedAt = now;
        var corrSessionNextVersion = this.AdvanceSessionRowVersion(
            session,
            command.ExpectedSessionConcurrencyVersion
        );

        this.unitOfWork.Add(
            new BrewEventRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewSessionId = session.Id,
                OperationId = operationId,
                Kind = "IngredientUsageCorrected",
                OccurredAt = mergedOccurredAt,
                Description =
                    $"Corrected usage of '{mergedOriginalName}' to {targetAmount} {currentRev.Unit}.",
                StepId = null,
                UsageId = usage.Id,
                MeasurementId = null,
                Metadata = null,
                CreatedAt = now,
            }
        );

        var corrWarnings = BuildUsageWarnings(
            oldPackage,
            mergedKind,
            mergedAa,
            DateOnly.FromDateTime(now.UtcDateTime)
        );
        var corrResult = new BrewIngredientUsageOperationResult(
            BrewIngredientUsageOperationStatus.Committed,
            operationId,
            session.Id,
            session.Status,
            corrSessionNextVersion,
            Usage: MapActualIngredient(usage, nextRevRow),
            VoidedUsageId: null,
            InventoryItemId: primaryPkgId ?? usage.InventoryItemId,
            PackageConcurrencyVersion: primaryPkgNextVersion,
            RemainingPackageAmount: primaryPkgRemaining,
            StockDeltaAmount: stockDeltaOnPrimaryPkg,
            Unit: currentRev.Unit,
            MissingPhysicalAmount: null,
            AvailablePhysicalAmount: null,
            RequiresTerminalSessionConfirmation: false,
            RequiresCrossPlanConfirmation: false,
            RequiresAssociationConfirmation: false,
            RequiresTargetPlanClarification: false,
            ProposedAffectedPlanId: increaseImpactPlan?.ProposedAffectedPlanId,
            AffectedPlans: increaseImpactPlan?.AffectedPlans ?? [],
            AssociationPreview: null,
            Warnings: corrWarnings,
            CommittedAt: now,
            WasReplayed: false
        );

        using var corrAudit = BrewSessionUsageAuditSnapshots.CreateOperationAudit(corrResult);
        this.unitOfWork.Add(
            CreateAuditRow(
                ownerId,
                operationId,
                session.Id,
                correctUsageAuditAction,
                now,
                corrAudit
            )
        );

        await this.unitOfWork.SaveChangesAsync(cancellationToken);
        usage.PlanIngredientId = mergedPlanIngredientId;
        usage.CurrentRevisionId = nextRevId;
        usage.UpdatedAt = now;
        this.MarkUpdatedAtModified(usage);
        await this.unitOfWork.SaveChangesAsync(cancellationToken);

        var corrRecalcResult = await this.actualResultAutoRecalculator.ApplyAfterDomainFlushAsync(
            session,
            new BrewActualResultWriteContext(ownerId, session.Id, corrSessionNextVersion, now),
            cancellationToken
        );
        if (!corrRecalcResult.IsSuccess)
        {
            return CommandResult<BrewIngredientUsageOperationResult>.Failure(
                corrRecalcResult.Error
                    ?? new CommandError(CommandFailureKind.InvalidData, "Calculation")
            );
        }

        await transaction.CommitAsync(cancellationToken);
        return CommandResult<BrewIngredientUsageOperationResult>.Success(corrResult);
    }

    public async Task<
        CommandResult<BrewIngredientUsageOperationResult>
    > AssociateStandaloneTransactionAsync(
        Guid ownerId,
        PreparedAssociateBrewUsageTransaction command,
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

        var (replayResult, earlyError) = await this.TryBeginIdempotentOperationAsync(
            ownerId,
            command.IdempotencyKey,
            associateTxOperationKind,
            command.RequestHash,
            command.ExpectedSessionConcurrencyVersion,
            associateTxAuditAction,
            acquireStockLock: true,
            acquirePlanLock: true,
            transaction,
            cancellationToken
        );
        if (replayResult is not null)
        {
            return replayResult;
        }

        if (earlyError is not null)
        {
            return CommandResult<BrewIngredientUsageOperationResult>.Failure(earlyError);
        }

        var (sessionRow, sessionError) = await this.LoadOwnedSessionForUsageMutationAsync(
            ownerId,
            command.BrewSessionId,
            command.ExpectedSessionConcurrencyVersion,
            cancellationToken
        );
        if (sessionError is not null)
        {
            return await RollbackCleanAndFailAsync(transaction, sessionError, cancellationToken);
        }

        var session = sessionRow!;
        if (command.OutsidePlan && command.PlanIngredientId.HasValue)
        {
            return await RollbackCleanAndFailAsync(
                transaction,
                new CommandError(CommandFailureKind.InvalidRequest, "OutsidePlan"),
                cancellationToken
            );
        }

        var txRow = await this
            .unitOfWork.GetTable<InventoryTransactionRow>()
            .AsNoTracking()
            .SingleOrDefaultAsync(
                t => t.UserId == ownerId && t.Id == command.InventoryTransactionId,
                cancellationToken
            );
        if (txRow is null)
        {
            return await RollbackCleanAndFailAsync(
                transaction,
                new CommandError(CommandFailureKind.NotFound, "InventoryTransactionId"),
                cancellationToken
            );
        }

        if (
            txRow.AmountDelta >= 0m
            || string.Equals(txRow.Kind, "BrewUsage", StringComparison.Ordinal)
            || string.Equals(txRow.Kind, "Receipt", StringComparison.Ordinal)
            || string.Equals(txRow.Kind, "Purchase", StringComparison.Ordinal)
            || string.Equals(txRow.Kind, "Return", StringComparison.Ordinal)
        )
        {
            return await RollbackCleanAndFailAsync(
                transaction,
                new CommandError(CommandFailureKind.Conflict, "InventoryTransactionId"),
                cancellationToken
            );
        }

        var package = await this
            .unitOfWork.GetTable<InventoryItemRow>()
            .AsNoTracking()
            .SingleOrDefaultAsync(
                i => i.UserId == ownerId && i.Id == txRow.InventoryItemId,
                cancellationToken
            );
        if (package is null)
        {
            return await RollbackCleanAndFailAsync(
                transaction,
                new CommandError(CommandFailureKind.InvalidData, "InventoryTransactionId"),
                cancellationToken
            );
        }

        if (
            string.Equals(package.InitialUnit, "each", StringComparison.Ordinal)
            && decimal.Truncate(command.Amount) != command.Amount
        )
        {
            return await RollbackCleanAndFailAsync(
                transaction,
                new CommandError(CommandFailureKind.InvalidRequest, "Amount"),
                cancellationToken
            );
        }

        var existingAllocSum =
            await this
                .unitOfWork.GetTable<UsageLedgerAllocationRow>()
                .AsNoTracking()
                .Where(a => a.UserId == ownerId && a.TransactionId == txRow.Id)
                .Select(a => (decimal?)a.ConsumedDelta)
                .SumAsync(cancellationToken)
            ?? 0m;

        var totalOutgoing = Math.Abs(txRow.AmountDelta);
        var remainingAllocatable = Math.Max(0m, totalOutgoing - existingAllocSum);
        if (command.Amount > remainingAllocatable)
        {
            return await RollbackCleanAndFailAsync(
                transaction,
                new CommandError(CommandFailureKind.Conflict, "Amount"),
                cancellationToken
            );
        }

        var (resolvedPlanIngredientId, planIngredientChoices, lineError) =
            await this.ResolveTrackedPlanIngredientAsync(
                ownerId,
                session.BrewPlanId,
                session.PlanRevisionId,
                command.PlanIngredientId,
                command.OutsidePlan,
                package,
                cancellationToken
            );
        if (lineError is not null)
        {
            return await RollbackCleanAndFailAsync(transaction, lineError, cancellationToken);
        }

        var preview = new StandaloneTransactionAssociationPreview(
            txRow.Id,
            package.Id,
            package.OriginalName,
            txRow.Kind,
            totalOutgoing,
            existingAllocSum,
            remainingAllocatable,
            package.InitialUnit,
            txRow.OccurredAt
        );

        // Ambiguous tracked plan-line gate runs BEFORE terminal/association confirmation
        if (planIngredientChoices is not null)
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return CommandResult<BrewIngredientUsageOperationResult>.Success(
                CreatePlanLineChoiceResult(
                    session,
                    package,
                    planIngredientChoices,
                    associationPreview: preview
                )
            );
        }

        var isTerminal = IsTerminalSessionStatus(session.Status);
        if (!command.ConfirmAssociation || (isTerminal && !command.ConfirmTerminalSessionMutation))
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return CommandResult<BrewIngredientUsageOperationResult>.Success(
                CreateGateResult(
                    BrewIngredientUsageOperationStatus.ConfirmationRequired,
                    session,
                    package,
                    package.InitialUnit,
                    requiresTerminalConfirmation: isTerminal
                        && !command.ConfirmTerminalSessionMutation,
                    requiresAssociationConfirmation: !command.ConfirmAssociation,
                    associationPreview: preview
                )
            );
        }

        var now = InventoryAuditJson.TruncateToUtcMicroseconds(this.timeProvider.GetUtcNow());
        var operationId = Guid.NewGuid();
        var usageId = Guid.NewGuid();
        var revisionId = Guid.NewGuid();
        var valuationId = await this.LoadLatestValuationIdAsync(
            ownerId,
            package.Id,
            cancellationToken
        );

        this.unitOfWork.Add(
            CreateCommittedOperationRow(
                operationId,
                ownerId,
                associateTxOperationKind,
                command.IdempotencyKey,
                command.RequestHash,
                now,
                session.BrewPlanId,
                session.Id
            )
        );

        var usageRow = new BrewIngredientUsageRow
        {
            Id = usageId,
            UserId = ownerId,
            BrewSessionId = session.Id,
            BrewPlanId = session.BrewPlanId,
            PlanIngredientId = resolvedPlanIngredientId,
            InventoryItemId = package.Id,
            CanonicalIngredientId = package.CanonicalIngredientId,
            StockMode = stockModeTracked,
            CurrentRevisionId = null,
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1L,
            PlanRevisionId = session.PlanRevisionId,
        };
        this.unitOfWork.Add(usageRow);

        var revisionRow = new BrewUsageRevisionRow
        {
            Id = revisionId,
            UserId = ownerId,
            UsageId = usageId,
            BrewSessionId = session.Id,
            RevisionNumber = 1,
            OperationId = operationId,
            OriginalName = package.OriginalName,
            CanonicalAtUseId = package.CanonicalIngredientId,
            Amount = command.Amount,
            Unit = package.InitialUnit,
            IngredientKind = package.IngredientKind,
            ManufacturerName = package.ManufacturerName,
            CountryOfOrigin = package.CountryOfOrigin,
            Form = package.Form,
            CropYear = package.CropYear,
            AlphaAcidPercent = package.AlphaAcidPercent,
            ColorEbc = package.ColorEbc,
            ExtractPercent = package.ExtractPercent,
            ExtractBasis = package.ExtractBasis,
            MoisturePercent = package.MoisturePercent,
            ConcentrationPercent = package.ConcentrationPercent,
            ConcentrationBasis = package.ConcentrationBasis,
            DensityGPerMl = package.DensityGPerMl,
            GrainState = package.GrainState,
            ValuationId = valuationId,
            OccurredAt = txRow.OccurredAt,
            IsVoid = false,
            Notes = command.Notes,
            CreatedAt = now,
        };
        this.unitOfWork.Add(revisionRow);

        this.unitOfWork.Add(
            new UsageLedgerAllocationRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                UsageId = usageId,
                InventoryItemId = package.Id,
                TransactionId = txRow.Id,
                OperationId = operationId,
                LineNumber = 0,
                ConsumedDelta = command.Amount,
                Kind = "Associate",
                ReversesId = null,
                CreatedAt = now,
            }
        );

        await this.FulfillOwnPlanReservationOnAssociationAsync(
            ownerId,
            session.BrewPlanId,
            session.PlanRevisionId,
            isTerminal,
            resolvedPlanIngredientId,
            package,
            command.Amount,
            operationId,
            now,
            cancellationToken
        );

        session.UpdatedAt = now;
        var sessionNextVersion = this.AdvanceSessionRowVersion(
            session,
            command.ExpectedSessionConcurrencyVersion
        );

        this.unitOfWork.Add(
            new BrewEventRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewSessionId = session.Id,
                OperationId = operationId,
                Kind = "StandaloneTransactionAssociated",
                OccurredAt = txRow.OccurredAt,
                Description =
                    $"Associated {command.Amount} {package.InitialUnit} from standalone transaction '{txRow.Kind}' for '{package.OriginalName}'.",
                StepId = null,
                UsageId = usageId,
                MeasurementId = null,
                Metadata = null,
                CreatedAt = now,
            }
        );

        var warnings = BuildUsageWarnings(
            package,
            package.IngredientKind,
            package.AlphaAcidPercent,
            DateOnly.FromDateTime(now.UtcDateTime)
        );
        var result = new BrewIngredientUsageOperationResult(
            BrewIngredientUsageOperationStatus.Committed,
            operationId,
            session.Id,
            session.Status,
            sessionNextVersion,
            Usage: MapActualIngredient(usageRow, revisionRow),
            VoidedUsageId: null,
            InventoryItemId: package.Id,
            PackageConcurrencyVersion: package.ConcurrencyVersion,
            RemainingPackageAmount: package.CurrentAmount,
            StockDeltaAmount: 0m,
            Unit: package.InitialUnit,
            MissingPhysicalAmount: null,
            AvailablePhysicalAmount: null,
            RequiresTerminalSessionConfirmation: false,
            RequiresCrossPlanConfirmation: false,
            RequiresAssociationConfirmation: false,
            RequiresTargetPlanClarification: false,
            ProposedAffectedPlanId: null,
            AffectedPlans: [],
            AssociationPreview: preview,
            Warnings: warnings,
            CommittedAt: now,
            WasReplayed: false
        );

        using var assocAudit = BrewSessionUsageAuditSnapshots.CreateOperationAudit(result);
        this.unitOfWork.Add(
            CreateAuditRow(
                ownerId,
                operationId,
                session.Id,
                associateTxAuditAction,
                now,
                assocAudit
            )
        );

        var saveError = await this.CommitTwoPhaseUsageRevisionAsync(
            transaction,
            session,
            ownerId,
            sessionNextVersion,
            now,
            usageRow,
            revisionRow.Id,
            advanceUsageVersion: false,
            cancellationToken
        );
        if (saveError is not null)
        {
            return CommandResult<BrewIngredientUsageOperationResult>.Failure(saveError);
        }

        return CommandResult<BrewIngredientUsageOperationResult>.Success(result);
    }
}
