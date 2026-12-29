using System.Globalization;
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
        if (!await this.VerifySessionNotStaleAsync(ownerId, session, cancellationToken))
        {
            return await RollbackCleanAndFailAsync(
                transaction,
                new CommandError(CommandFailureKind.Conflict, "ExpectedSessionConcurrencyVersion"),
                cancellationToken
            );
        }

        if (
            command.TargetAffectedPlanId.HasValue
            && command.ExplicitAffectedPlanChoices is { Count: > 0 }
        )
        {
            return await RollbackCleanAndFailAsync(
                transaction,
                new CommandError(CommandFailureKind.InvalidRequest, "ExplicitAffectedPlanChoices"),
                cancellationToken
            );
        }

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

        if (
            usage.BrewPlanId != session.BrewPlanId
            || usage.PlanRevisionId != session.PlanRevisionId
        )
        {
            return await RollbackCleanAndFailAsync(
                transaction,
                new CommandError(CommandFailureKind.InvalidData, "PlanRevisionId"),
                cancellationToken
            );
        }

        if (!await this.VerifyUsageNotStaleAsync(ownerId, usage, cancellationToken))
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
            if (!await this.VerifyPackageNotStaleAsync(ownerId, oldPackage, cancellationToken))
            {
                return await RollbackCleanAndFailAsync(
                    transaction,
                    new CommandError(
                        CommandFailureKind.Conflict,
                        "ExpectedPackageConcurrencyVersion"
                    ),
                    cancellationToken
                );
            }

            if (!string.Equals(oldPackage.InitialUnit, currentRev.Unit, StringComparison.Ordinal))
            {
                return await RollbackCleanAndFailAsync(
                    transaction,
                    new CommandError(CommandFailureKind.InvalidData, "Unit"),
                    cancellationToken
                );
            }
        }
        else if (isTracked)
        {
            return await RollbackCleanAndFailAsync(
                transaction,
                new CommandError(CommandFailureKind.InvalidData, "InventoryItemId"),
                cancellationToken
            );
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
                !await this.VerifyPackageNotStaleAsync(
                    ownerId,
                    replacementPackage,
                    cancellationToken
                )
            )
            {
                return await RollbackCleanAndFailAsync(
                    transaction,
                    new CommandError(
                        CommandFailureKind.Conflict,
                        "ExpectedReplacementPackageConcurrencyVersion"
                    ),
                    cancellationToken
                );
            }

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

        // Merge revision fields and validate DB constraints BEFORE projection/confirmation/writes
        T? ResolveUsageProperty<T>(
            BrewSessionFieldPatch<T> patch,
            T? replacementValue,
            T? currentValue
        ) =>
            patch.IsSpecified
                ? patch.Value
                : (replacementPackage is not null ? replacementValue : currentValue);

        var mergedOriginalName = ResolveUsageProperty(
            command.OriginalName,
            replacementPackage?.OriginalName,
            currentRev.OriginalName
        )!;
        var mergedKind = ResolveUsageProperty(
            command.IngredientKind,
            replacementPackage?.IngredientKind,
            currentRev.IngredientKind
        );
        var mergedMfg = ResolveUsageProperty(
            command.ManufacturerName,
            replacementPackage?.ManufacturerName,
            currentRev.ManufacturerName
        );
        var mergedCountry = ResolveUsageProperty(
            command.CountryOfOrigin,
            replacementPackage?.CountryOfOrigin,
            currentRev.CountryOfOrigin
        );
        var mergedForm = ResolveUsageProperty(
            command.Form,
            replacementPackage?.Form,
            currentRev.Form
        );
        var mergedCropYear = ResolveUsageProperty(
            command.CropYear,
            replacementPackage?.CropYear,
            currentRev.CropYear
        );
        var mergedAa = ResolveUsageProperty(
            command.AlphaAcidPercent,
            replacementPackage?.AlphaAcidPercent,
            currentRev.AlphaAcidPercent
        );
        var mergedColor = ResolveUsageProperty(
            command.ColorEbc,
            replacementPackage?.ColorEbc,
            currentRev.ColorEbc
        );
        var mergedExtract = ResolveUsageProperty(
            command.ExtractPercent,
            replacementPackage?.ExtractPercent,
            currentRev.ExtractPercent
        );
        var mergedExtractBasis = ResolveUsageProperty(
            command.ExtractBasis,
            replacementPackage?.ExtractBasis,
            currentRev.ExtractBasis
        );
        var mergedMoisture = ResolveUsageProperty(
            command.MoisturePercent,
            replacementPackage?.MoisturePercent,
            currentRev.MoisturePercent
        );
        var mergedConc = ResolveUsageProperty(
            command.ConcentrationPercent,
            replacementPackage?.ConcentrationPercent,
            currentRev.ConcentrationPercent
        );
        var mergedConcBasis = ResolveUsageProperty(
            command.ConcentrationBasis,
            replacementPackage?.ConcentrationBasis,
            currentRev.ConcentrationBasis
        );
        var mergedDensity = ResolveUsageProperty(
            command.DensityGPerMl,
            replacementPackage?.DensityGPerMl,
            currentRev.DensityGPerMl
        );
        var mergedGrainState = ResolveUsageProperty(
            command.GrainState,
            replacementPackage?.GrainState,
            currentRev.GrainState
        );
        var mergedOccurredAt = command.OccurredAt.IsSpecified
            ? command.OccurredAt.Value
            : currentRev.OccurredAt;
        var mergedNotes = command.Notes.IsSpecified ? command.Notes.Value : currentRev.Notes;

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

        // Physical stock check BEFORE allocation/projection/confirmation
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
        }

        var allocations = await this
            .unitOfWork.GetTable<UsageLedgerAllocationRow>()
            .AsNoTracking()
            .Where(a => a.UserId == ownerId && a.UsageId == usage.Id)
            .OrderBy(a => a.CreatedAt)
            .ThenBy(a => a.Id)
            .ToListAsync(cancellationToken);

        var (validatedAllocations, allocError) = ValidateAndComputeAllocationBalances(
            usage,
            isTracked,
            currentRev.Amount,
            allocations
        );
        if (allocError is not null)
        {
            return await RollbackCleanAndFailAsync(transaction, allocError, cancellationToken);
        }

        var allocBalances = validatedAllocations!;
        var stockEffectError = await this.ValidateStockEffectTransactionsAsync(
            ownerId,
            allocBalances.StockEffectAllocations,
            cancellationToken
        );
        if (stockEffectError is not null)
        {
            return await RollbackCleanAndFailAsync(
                transaction,
                stockEffectError,
                cancellationToken
            );
        }

        var (computedDeltaPlan, deltaError) = ComputeCorrectionDeltaPlan(
            command.VoidUsage,
            isTracked,
            oldPackage,
            replacementPackage,
            currentRev.Amount,
            targetAmount,
            allocBalances
        );
        if (deltaError is not null)
        {
            return await RollbackCleanAndFailAsync(transaction, deltaError, cancellationToken);
        }

        var deltaPlan = computedDeltaPlan!;
        var lastStockEffectTxId = allocBalances.LastStockEffectTxId;

        Guid? oldEffectivePlanIngredientId = usage.PlanIngredientId;
        var oldRecoveredFromLegacyEvent = false;
        EffectiveTrackedUsageLoadResult? preloadedHistory = null;

        if (isTracked)
        {
            var historyLoad = await this.LoadEffectiveOwnTrackedUsagesAsync(
                ownerId,
                session.Id,
                session.BrewPlanId,
                session.PlanRevisionId,
                currentRev.Unit,
                cancellationToken
            );
            if (!historyLoad.IsSuccess)
            {
                return await RollbackCleanAndFailAsync(
                    transaction,
                    historyLoad.Error!,
                    cancellationToken
                );
            }

            preloadedHistory = historyLoad.Value!;
            var existingFact = preloadedHistory.Facts.SingleOrDefault(f => f.UsageId == usage.Id);
            if (existingFact is null)
            {
                return await RollbackCleanAndFailAsync(
                    transaction,
                    new CommandError(CommandFailureKind.InvalidData, "UsageId"),
                    cancellationToken
                );
            }

            oldEffectivePlanIngredientId = existingFact.PlanIngredientId;
            oldRecoveredFromLegacyEvent = existingFact.RecoveredFromLegacyEvent;
        }

        var mergedPlanIngredientId = command.VoidUsage
            ? null
            : (
                command.PlanIngredientId.IsSpecified
                    ? command.PlanIngredientId.Value
                    : oldEffectivePlanIngredientId
            );

        BrewUsageProjectionEvidence? projectionEvidence = null;
        IReadOnlyList<AffectedBrewPlanImpact> affectedPlans = [];
        Guid? proposedAffectedPlanId = null;
        VerifiedUsageConfirmation? verifiedConfirmation = null;

        var needsProjection = isTracked || replacementPackage is not null;
        if (needsProjection)
        {
            var displayPkg = replacementPackage ?? oldPackage!;
            var gateWarnings = BuildUsageWarnings(
                displayPkg,
                mergedKind,
                mergedAa,
                DateOnly.FromDateTime(now.UtcDateTime)
            );
            var correctionKind = command.VoidUsage
                ? "Void"
                : (replacementPackage is not null ? "PackageSwap" : "Correct");

            BrewUsageProjectionRequest projRequest;
            if (!isTracked && replacementPackage is not null)
            {
                projRequest = new BrewUsageProjectionRequest(
                    ownerId,
                    session.Id,
                    session.BrewPlanId,
                    session.PlanRevisionId,
                    SessionIsActive: !IsTerminalSessionStatus(session.Status),
                    Unit: currentRev.Unit,
                    OperationKind: BrewUsageProjectionOperationKind.Record,
                    ExistingUsageId: null,
                    ProposedPlanIngredientId: mergedPlanIngredientId,
                    ProposedAmount: targetAmount,
                    PackageDeltas: deltaPlan.PackageDeltas,
                    ExplicitAffectedPlanChoices: command.ExplicitAffectedPlanChoices ?? [],
                    ExplicitSiblingLineChoices: command.ExplicitSiblingLineChoices ?? []
                );
            }
            else
            {
                var projOp = command.VoidUsage
                    ? BrewUsageProjectionOperationKind.Void
                    : (
                        replacementPackage is not null
                            ? BrewUsageProjectionOperationKind.PackageSwap
                            : BrewUsageProjectionOperationKind.Correct
                    );
                projRequest = new BrewUsageProjectionRequest(
                    ownerId,
                    session.Id,
                    session.BrewPlanId,
                    session.PlanRevisionId,
                    SessionIsActive: !IsTerminalSessionStatus(session.Status),
                    Unit: currentRev.Unit,
                    OperationKind: projOp,
                    ExistingUsageId: usage.Id,
                    ProposedPlanIngredientId: mergedPlanIngredientId,
                    ProposedAmount: command.VoidUsage ? 0m : targetAmount,
                    PackageDeltas: deltaPlan.PackageDeltas,
                    ExplicitAffectedPlanChoices: command.ExplicitAffectedPlanChoices ?? [],
                    ExplicitSiblingLineChoices: command.ExplicitSiblingLineChoices ?? []
                );
            }

            var intentHash = BuildCorrectionIntentHash(
                command,
                correctionKind,
                usage,
                currentRev,
                oldEffectivePlanIngredientId,
                oldRecoveredFromLegacyEvent,
                oldPackage,
                replacementPackage,
                mergedPlanIngredientId,
                command.VoidUsage ? 0m : targetAmount,
                command.VoidUsage,
                deltaPlan,
                lastStockEffectTxId
            );

            var gateRequest = new UsageImpactGateRequest(
                ownerId,
                correctUsageOperationKind,
                command.IdempotencyKey,
                command.BrewSessionId,
                session.Status,
                session.ConcurrencyVersion,
                mergedPlanIngredientId,
                OutsidePlan: !mergedPlanIngredientId.HasValue,
                intentHash,
                command.ConfirmCrossPlanReservationImpact,
                command.ConfirmSiblingReservationImpact,
                command.TargetAffectedPlanId,
                command.ExplicitAffectedPlanChoices,
                command.ConfirmedPreviewHash,
                command.ConfirmOwnReservationImpact,
                command.ExplicitSiblingLineChoices
            );

            var gateOutcome = await this.EvaluateProjectionGateAsync(
                gateRequest,
                session,
                displayPkg,
                projRequest,
                gateWarnings,
                cancellationToken,
                preloadedHistory: isTracked ? preloadedHistory : null
            );
            if (gateOutcome.Error is not null)
            {
                return await RollbackCleanAndFailAsync(
                    transaction,
                    gateOutcome.Error,
                    cancellationToken
                );
            }

            if (gateOutcome.GateResult is not null)
            {
                await transaction.RollbackCleanAsync(cancellationToken);
                return CommandResult<BrewIngredientUsageOperationResult>.Success(
                    gateOutcome.GateResult
                );
            }

            projectionEvidence = gateOutcome.ProjectionEvidence;
            affectedPlans = gateOutcome.AffectedPlans;
            proposedAffectedPlanId = gateOutcome.ProposedAffectedPlanId;
            verifiedConfirmation = gateOutcome.VerifiedConfirmation;
            if (verifiedConfirmation is not null)
            {
                now = verifiedConfirmation.VerifiedAtUtc;
            }
        }
        else
        {
            if (command.ConfirmedPreviewHash is not null)
            {
                return await RollbackCleanAndFailAsync(
                    transaction,
                    new CommandError(CommandFailureKind.Conflict, "ConfirmedPreviewHash"),
                    cancellationToken
                );
            }

            if (command.TargetAffectedPlanId.HasValue)
            {
                return await RollbackCleanAndFailAsync(
                    transaction,
                    new CommandError(CommandFailureKind.InvalidRequest, "TargetAffectedPlanId"),
                    cancellationToken
                );
            }

            if (command.ExplicitAffectedPlanChoices is { Count: > 0 })
            {
                return await RollbackCleanAndFailAsync(
                    transaction,
                    new CommandError(
                        CommandFailureKind.InvalidRequest,
                        "ExplicitAffectedPlanChoices"
                    ),
                    cancellationToken
                );
            }

            if (command.ExplicitSiblingLineChoices is { Count: > 0 })
            {
                return await RollbackCleanAndFailAsync(
                    transaction,
                    new CommandError(
                        CommandFailureKind.InvalidRequest,
                        "ExplicitSiblingLineChoices"
                    ),
                    cancellationToken
                );
            }
        }

        var operationId = Guid.NewGuid();
        if (projectionEvidence is not null)
        {
            var applyResult = await this.ApplyProjectedReservationEffectsAsync(
                ownerId,
                operationId,
                projectionEvidence,
                now,
                cancellationToken
            );
            if (!applyResult.IsSuccess)
            {
                return await RollbackCleanAndFailAsync(
                    transaction,
                    applyResult.Error!,
                    cancellationToken
                );
            }
        }

        var operationRow = CreateCommittedOperationRow(
            operationId,
            ownerId,
            correctUsageOperationKind,
            command.IdempotencyKey,
            command.RequestHash,
            now,
            session.BrewPlanId,
            session.Id
        );
        if (verifiedConfirmation is not null)
        {
            operationRow.ConfirmedAt = verifiedConfirmation.ConfirmedAtUtc;
            operationRow.ConfirmedPreviewHash = verifiedConfirmation.PreviewHash;
            operationRow.ConfirmationSourceMessageId = verifiedConfirmation.SourceMessageId;
            operationRow.ConfirmationCallbackDigest = verifiedConfirmation.CallbackDigestCopy;
        }

        this.unitOfWork.Add(operationRow);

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

            if (deltaPlan.StockReturnAmount > 0m && oldPackage is not null)
            {
                var returnTxId = Guid.NewGuid();
                oldPackage.CurrentAmount += deltaPlan.StockReturnAmount;
                oldPackage.UpdatedAt = now;
                this.MarkUpdatedAtModified(oldPackage);
                primaryPkgId = oldPackage.Id;
                primaryPkgNextVersion = oldPackage.ConcurrencyVersion + 1L;
                primaryPkgRemaining = oldPackage.CurrentAmount;
                stockDeltaOnPrimaryPkg = deltaPlan.StockReturnAmount;

                this.unitOfWork.Add(
                    new InventoryTransactionRow
                    {
                        Id = returnTxId,
                        UserId = ownerId,
                        InventoryItemId = oldPackage.Id,
                        OperationId = operationId,
                        LineNumber = txLine++,
                        Kind = "Correction",
                        AmountDelta = deltaPlan.StockReturnAmount,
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
                        ConsumedDelta = -deltaPlan.StockReturnAmount,
                        Kind = "StockEffect",
                        ReversesId = null,
                        CreatedAt = now,
                    }
                );
            }

            foreach (var rev in deltaPlan.AssociateReversals)
            {
                this.unitOfWork.Add(
                    new UsageLedgerAllocationRow
                    {
                        Id = Guid.NewGuid(),
                        UserId = ownerId,
                        UsageId = usage.Id,
                        InventoryItemId = rev.InventoryItemId,
                        TransactionId = rev.TransactionId,
                        OperationId = operationId,
                        LineNumber = allocLine++,
                        ConsumedDelta = -rev.Amount,
                        Kind = "ReverseAssociation",
                        ReversesId = rev.ReversesAllocationId,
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

                var (voidEventMetadataDoc, _) = BuildCorrectionEventMetadata(
                    action: "Void",
                    normalizedReason: command.Reason,
                    explicitPlanLineDetach: command.PlanIngredientId.IsSpecified
                        && !command.PlanIngredientId.Value.HasValue,
                    oldUsageId: usage.Id,
                    oldRevision: currentRev,
                    oldInventoryItemId: usage.InventoryItemId,
                    oldEffectivePlanIngredientId: oldEffectivePlanIngredientId,
                    newUsageId: null,
                    newActiveRevision: null,
                    newInventoryItemId: null,
                    newEffectivePlanIngredientId: null,
                    voidRevisionId: voidRevId
                );
                using var voidEventMetadata = voidEventMetadataDoc;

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
                        Metadata = voidEventMetadata,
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
                    ProposedAffectedPlanId: proposedAffectedPlanId,
                    AffectedPlans: affectedPlans,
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

                var voidSaveErr1 = await this.SaveWithExceptionMappingAsync(cancellationToken);
                if (voidSaveErr1 is not null)
                {
                    return CommandResult<BrewIngredientUsageOperationResult>.Failure(voidSaveErr1);
                }

                usage.CurrentRevisionId = voidRevId;
                usage.UpdatedAt = now;
                this.MarkUpdatedAtModified(usage);
                var voidSaveErr2 = await this.SaveWithExceptionMappingAsync(cancellationToken);
                if (voidSaveErr2 is not null)
                {
                    return CommandResult<BrewIngredientUsageOperationResult>.Failure(voidSaveErr2);
                }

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

                var voidCommitError = await this.CommitWithConfirmationExpiryGuardAsync(
                    transaction,
                    verifiedConfirmation?.ExpiresAtUtc,
                    cancellationToken
                );
                if (voidCommitError is not null)
                {
                    return CommandResult<BrewIngredientUsageOperationResult>.Failure(
                        voidCommitError
                    );
                }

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

            session.UpdatedAt = now;
            var swapSessionNextVersion = this.AdvanceSessionRowVersion(
                session,
                command.ExpectedSessionConcurrencyVersion
            );

            var (swapEventMetadataDoc, _) = BuildCorrectionEventMetadata(
                action: "PackageSwap",
                normalizedReason: command.Reason,
                explicitPlanLineDetach: command.PlanIngredientId.IsSpecified
                    && !command.PlanIngredientId.Value.HasValue,
                oldUsageId: usage.Id,
                oldRevision: currentRev,
                oldInventoryItemId: usage.InventoryItemId,
                oldEffectivePlanIngredientId: oldEffectivePlanIngredientId,
                newUsageId: newUsageId,
                newActiveRevision: newRevRow,
                newInventoryItemId: repPkg.Id,
                newEffectivePlanIngredientId: mergedPlanIngredientId,
                voidRevisionId: voidRevId
            );
            using var swapEventMetadata = swapEventMetadataDoc;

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
                        $"Replaced package for '{mergedOriginalName}' ({targetAmount.ToString(CultureInfo.InvariantCulture)} {repPkg.InitialUnit}).",
                    StepId = null,
                    UsageId = newUsageId,
                    MeasurementId = null,
                    Metadata = swapEventMetadata,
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
                ProposedAffectedPlanId: proposedAffectedPlanId,
                AffectedPlans: affectedPlans,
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

            var swapSaveErr1 = await this.SaveWithExceptionMappingAsync(cancellationToken);
            if (swapSaveErr1 is not null)
            {
                return CommandResult<BrewIngredientUsageOperationResult>.Failure(swapSaveErr1);
            }

            usage.CurrentRevisionId = voidRevId;
            usage.UpdatedAt = now;
            this.MarkUpdatedAtModified(usage);
            var swapSaveErr2 = await this.SaveWithExceptionMappingAsync(cancellationToken);
            if (swapSaveErr2 is not null)
            {
                return CommandResult<BrewIngredientUsageOperationResult>.Failure(swapSaveErr2);
            }

            newUsageRow.CurrentRevisionId = newRevRow.Id;
            CommandError? swapSaveErr3;
            using (this.dbContext.SuppressConcurrencyVersionAdvance())
            {
                swapSaveErr3 = await this.SaveWithExceptionMappingAsync(cancellationToken);
            }

            if (swapSaveErr3 is not null)
            {
                return CommandResult<BrewIngredientUsageOperationResult>.Failure(swapSaveErr3);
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

            var swapCommitError = await this.CommitWithConfirmationExpiryGuardAsync(
                transaction,
                verifiedConfirmation?.ExpiresAtUtc,
                cancellationToken
            );
            if (swapCommitError is not null)
            {
                return CommandResult<BrewIngredientUsageOperationResult>.Failure(swapCommitError);
            }

            return CommandResult<BrewIngredientUsageOperationResult>.Success(swapResult);
        }

        // Standard amount / metadata revision on existing usage
        if (deltaPlan.StockIncreaseAmount > 0m && isTracked)
        {
            var pkg = oldPackage!;
            var txId = Guid.NewGuid();
            pkg.CurrentAmount -= deltaPlan.StockIncreaseAmount;
            pkg.UpdatedAt = now;
            this.MarkUpdatedAtModified(pkg);
            primaryPkgId = pkg.Id;
            primaryPkgNextVersion = pkg.ConcurrencyVersion + 1L;
            primaryPkgRemaining = pkg.CurrentAmount;
            stockDeltaOnPrimaryPkg = -deltaPlan.StockIncreaseAmount;

            this.unitOfWork.Add(
                new InventoryTransactionRow
                {
                    Id = txId,
                    UserId = ownerId,
                    InventoryItemId = pkg.Id,
                    OperationId = operationId,
                    LineNumber = txLine++,
                    Kind = "Correction",
                    AmountDelta = -deltaPlan.StockIncreaseAmount,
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
                    ConsumedDelta = deltaPlan.StockIncreaseAmount,
                    Kind = "StockEffect",
                    ReversesId = null,
                    CreatedAt = now,
                }
            );
        }
        else if (deltaPlan.StockReturnAmount > 0m && oldPackage is not null)
        {
            var pkg = oldPackage;
            var txId = Guid.NewGuid();
            pkg.CurrentAmount += deltaPlan.StockReturnAmount;
            pkg.UpdatedAt = now;
            this.MarkUpdatedAtModified(pkg);
            primaryPkgId = pkg.Id;
            primaryPkgNextVersion = pkg.ConcurrencyVersion + 1L;
            primaryPkgRemaining = pkg.CurrentAmount;
            stockDeltaOnPrimaryPkg = deltaPlan.StockReturnAmount;

            this.unitOfWork.Add(
                new InventoryTransactionRow
                {
                    Id = txId,
                    UserId = ownerId,
                    InventoryItemId = pkg.Id,
                    OperationId = operationId,
                    LineNumber = txLine++,
                    Kind = "Correction",
                    AmountDelta = deltaPlan.StockReturnAmount,
                    CorrectionOfId = lastStockEffectTxId,
                    OccurredAt = mergedOccurredAt,
                    Reason = command.Reason ?? $"Reduced brew session usage: {mergedOriginalName}",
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
                    ConsumedDelta = -deltaPlan.StockReturnAmount,
                    Kind = "StockEffect",
                    ReversesId = null,
                    CreatedAt = now,
                }
            );
        }

        foreach (var rev in deltaPlan.AssociateReversals)
        {
            this.unitOfWork.Add(
                new UsageLedgerAllocationRow
                {
                    Id = Guid.NewGuid(),
                    UserId = ownerId,
                    UsageId = usage.Id,
                    InventoryItemId = rev.InventoryItemId,
                    TransactionId = rev.TransactionId,
                    OperationId = operationId,
                    LineNumber = allocLine++,
                    ConsumedDelta = -rev.Amount,
                    Kind = "ReverseAssociation",
                    ReversesId = rev.ReversesAllocationId,
                    CreatedAt = now,
                }
            );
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

        var (corrEventMetadataDoc, corrChangedFields) = BuildCorrectionEventMetadata(
            action: "Correct",
            normalizedReason: command.Reason,
            explicitPlanLineDetach: command.PlanIngredientId.IsSpecified
                && !command.PlanIngredientId.Value.HasValue,
            oldUsageId: usage.Id,
            oldRevision: currentRev,
            oldInventoryItemId: usage.InventoryItemId,
            oldEffectivePlanIngredientId: oldEffectivePlanIngredientId,
            newUsageId: usage.Id,
            newActiveRevision: nextRevRow,
            newInventoryItemId: usage.InventoryItemId,
            newEffectivePlanIngredientId: mergedPlanIngredientId,
            voidRevisionId: null
        );
        using var corrEventMetadata = corrEventMetadataDoc;

        this.unitOfWork.Add(
            new BrewEventRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewSessionId = session.Id,
                OperationId = operationId,
                Kind = "IngredientUsageCorrected",
                OccurredAt = mergedOccurredAt,
                Description = BuildCorrectionEventDescription(
                    mergedOriginalName,
                    currentRev.Amount,
                    targetAmount,
                    currentRev.Unit,
                    corrChangedFields
                ),
                StepId = null,
                UsageId = usage.Id,
                MeasurementId = null,
                Metadata = corrEventMetadata,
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
            Usage: MapActualIngredient(usage, nextRevRow) with
            {
                PlanIngredientId = mergedPlanIngredientId,
            },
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
            ProposedAffectedPlanId: proposedAffectedPlanId,
            AffectedPlans: affectedPlans,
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

        var corrSaveErr1 = await this.SaveWithExceptionMappingAsync(cancellationToken);
        if (corrSaveErr1 is not null)
        {
            return CommandResult<BrewIngredientUsageOperationResult>.Failure(corrSaveErr1);
        }

        usage.PlanIngredientId = mergedPlanIngredientId;
        usage.CurrentRevisionId = nextRevId;
        usage.UpdatedAt = now;
        this.MarkUpdatedAtModified(usage);
        var corrSaveErr2 = await this.SaveWithExceptionMappingAsync(cancellationToken);
        if (corrSaveErr2 is not null)
        {
            return CommandResult<BrewIngredientUsageOperationResult>.Failure(corrSaveErr2);
        }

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

        var corrCommitError = await this.CommitWithConfirmationExpiryGuardAsync(
            transaction,
            verifiedConfirmation?.ExpiresAtUtc,
            cancellationToken
        );
        if (corrCommitError is not null)
        {
            return CommandResult<BrewIngredientUsageOperationResult>.Failure(corrCommitError);
        }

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
            if (
                replayResult.IsSuccess
                && replayResult.Value?.AssociationPreview is { } replayPreview
                && (
                    replayPreview.InventoryTransactionId != command.InventoryTransactionId
                    || replayResult.Value.Usage is null
                    || replayResult.Value.Usage.Amount != command.Amount
                )
            )
            {
                return CommandResult<BrewIngredientUsageOperationResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey")
                );
            }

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
        if (!await this.VerifySessionNotStaleAsync(ownerId, session, cancellationToken))
        {
            return await RollbackCleanAndFailAsync(
                transaction,
                new CommandError(CommandFailureKind.Conflict, "ExpectedSessionConcurrencyVersion"),
                cancellationToken
            );
        }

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

        var isEachUnit = string.Equals(package.InitialUnit, "each", StringComparison.Ordinal);
        if (isEachUnit && decimal.Truncate(command.Amount) != command.Amount)
        {
            return await RollbackCleanAndFailAsync(
                transaction,
                new CommandError(CommandFailureKind.InvalidRequest, "Amount"),
                cancellationToken
            );
        }

        var (capacity, capacityError) = await this.LoadAndValidateSourceTransactionAllocationAsync(
            ownerId,
            txRow,
            isEachUnit,
            cancellationToken
        );
        if (capacityError is not null)
        {
            return await RollbackCleanAndFailAsync(transaction, capacityError, cancellationToken);
        }

        var totalOutgoing = capacity!.TotalOutgoing;
        var existingAllocSum = capacity.AlreadyAllocated;
        var remainingAllocatable = capacity.RemainingAllocatable;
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

        var projRequest = new BrewUsageProjectionRequest(
            ownerId,
            session.Id,
            session.BrewPlanId,
            session.PlanRevisionId,
            SessionIsActive: !isTerminal,
            Unit: package.InitialUnit,
            OperationKind: BrewUsageProjectionOperationKind.Associate,
            ExistingUsageId: null,
            ProposedPlanIngredientId: resolvedPlanIngredientId,
            ProposedAmount: command.Amount,
            PackageDeltas: [new(package.Id, 0m)],
            ExplicitAffectedPlanChoices: []
        );

        var projResult = await this.BuildUsageProjectionAsync(projRequest, cancellationToken);
        if (!projResult.IsSuccess)
        {
            return await RollbackCleanAndFailAsync(
                transaction,
                projResult.Error!,
                cancellationToken
            );
        }

        var projectionEvidence = projResult.Value!;
        if (
            projectionEvidence.Result.Status
            != BrewSessionUsageProjection.UsageProjectionStatus.Valid
        )
        {
            return await RollbackCleanAndFailAsync(
                transaction,
                new CommandError(CommandFailureKind.InvalidData, "ProjectionResult"),
                cancellationToken
            );
        }

        if (
            projectionEvidence.Result.OtherPlanChanges.Count > 0
            || projectionEvidence.Result.SiblingChanges.Count > 0
            || projectionEvidence.Result.OwnReservationReductions.Count > 0
            || projectionEvidence.Result.RequiresOtherPlanConfirmation
            || projectionEvidence.Result.RequiresSiblingConfirmation
            || projectionEvidence.Result.RequiresOwnReservationConfirmation
        )
        {
            return await RollbackCleanAndFailAsync(
                transaction,
                new CommandError(CommandFailureKind.Conflict, "InventoryReservation"),
                cancellationToken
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

        var applyResult = await this.ApplyProjectedReservationEffectsAsync(
            ownerId,
            operationId,
            projectionEvidence,
            now,
            cancellationToken
        );
        if (!applyResult.IsSuccess)
        {
            return await RollbackCleanAndFailAsync(
                transaction,
                applyResult.Error!,
                cancellationToken
            );
        }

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
