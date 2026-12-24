using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.BrewSessions.Models.Commands;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed partial class BrewSessionUsageWriteRepository : IBrewSessionUsageWriteRepository
{
    private const string recordUsageOperationKind = "RecordBrewIngredientUsage";
    private const string correctUsageOperationKind = "CorrectBrewIngredientUsage";
    private const string associateTxOperationKind = "AssociateBrewUsageTransaction";

    private const string auditEntityKind = "BrewSession";
    private const string recordUsageAuditAction = "BrewIngredientUsageRecorded";
    private const string correctUsageAuditAction = "BrewIngredientUsageCorrected";
    private const string associateTxAuditAction = "BrewUsageTransactionAssociated";

    private const string stockModeTracked = "Tracked";
    private const string stockModeAssumed = "AssumedAvailable";

    private readonly IUnitOfWork unitOfWork;
    private readonly BrewBotDbContext dbContext;
    private readonly IBrewActualResultAutoRecalculator actualResultAutoRecalculator;
    private readonly TimeProvider timeProvider;
    private readonly IBrewSessionUsageConfirmationContext confirmationContext;

    public BrewSessionUsageWriteRepository(
        IUnitOfWork unitOfWork,
        BrewBotDbContext dbContext,
        IBrewActualResultAutoRecalculator actualResultAutoRecalculator,
        TimeProvider timeProvider,
        IBrewSessionUsageConfirmationContext? confirmationContext = null
    )
    {
        this.unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
        this.dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        this.actualResultAutoRecalculator =
            actualResultAutoRecalculator
            ?? throw new ArgumentNullException(nameof(actualResultAutoRecalculator));
        this.timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
        this.confirmationContext =
            confirmationContext ?? new UnavailableBrewSessionUsageConfirmationContext();
    }

    public async Task<CommandResult<BrewIngredientUsageOperationResult>> RecordIngredientUsageAsync(
        Guid ownerId,
        PreparedRecordBrewIngredientUsage command,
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
            recordUsageOperationKind,
            command.RequestHash,
            command.ExpectedSessionConcurrencyVersion,
            recordUsageAuditAction,
            acquireStockLock: string.Equals(
                command.StockMode,
                stockModeTracked,
                StringComparison.Ordinal
            ),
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

        var now = BrewSessionBoilStepValidation.NormalizeUtcToMicroseconds(
            this.timeProvider.GetUtcNow()
        );
        var isTracked = string.Equals(
            command.StockMode,
            stockModeTracked,
            StringComparison.Ordinal
        );

        InventoryItemRow? package = null;
        Guid? resolvedAssumedCanonicalId = null;
        Guid? resolvedPlanIngredientId = command.PlanIngredientId;
        IReadOnlyList<BrewUsagePlanLineChoice>? planIngredientChoices = null;
        if (command.OutsidePlan && command.PlanIngredientId.HasValue)
        {
            return await RollbackCleanAndFailAsync(
                transaction,
                new CommandError(CommandFailureKind.InvalidRequest, "OutsidePlan"),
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

        if (isTracked)
        {
            var (loadedPkg, pkgError) = await this.LoadOwnedPackageForUsageAsync(
                ownerId,
                command.InventoryItemId!.Value,
                command.ExpectedPackageConcurrencyVersion,
                "InventoryItemId",
                "ExpectedPackageConcurrencyVersion",
                cancellationToken
            );
            if (pkgError is not null)
            {
                return await RollbackCleanAndFailAsync(transaction, pkgError, cancellationToken);
            }

            package = loadedPkg!;
            if (!await this.VerifyPackageNotStaleAsync(ownerId, package, cancellationToken))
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

            if (!string.Equals(package.InitialUnit, command.Unit, StringComparison.Ordinal))
            {
                return await RollbackCleanAndFailAsync(
                    transaction,
                    new CommandError(CommandFailureKind.InvalidRequest, "Unit"),
                    cancellationToken
                );
            }

            var (resolvedLineId, choices, lineError) = await this.ResolveTrackedPlanIngredientAsync(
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

            resolvedPlanIngredientId = resolvedLineId;
            planIngredientChoices = choices;
        }
        else
        {
            var (resolvedId, policyError) = await this.ResolveAndValidateAssumedAvailableAsync(
                ownerId,
                session.BrewPlanId,
                session.PlanRevisionId,
                command.CanonicalIngredientId,
                command.PlanIngredientId,
                cancellationToken
            );
            if (policyError is not null)
            {
                return await RollbackCleanAndFailAsync(transaction, policyError, cancellationToken);
            }

            resolvedAssumedCanonicalId = resolvedId;
            if (command.OutsidePlan)
            {
                resolvedPlanIngredientId = null;
            }
        }

        var warnings = BuildUsageWarnings(
            package,
            command.IngredientKind ?? package?.IngredientKind,
            command.AlphaAcidPercent ?? package?.AlphaAcidPercent,
            DateOnly.FromDateTime(now.UtcDateTime)
        );

        // Ambiguous tracked plan-line gate runs BEFORE terminal/shortage/cross-plan confirmation
        if (planIngredientChoices is not null)
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return CommandResult<BrewIngredientUsageOperationResult>.Success(
                CreatePlanLineChoiceResult(
                    session,
                    package!,
                    planIngredientChoices,
                    warnings: warnings
                )
            );
        }

        // Terminal session confirmation gate (Completed / Cancelled)
        if (IsTerminalSessionStatus(session.Status) && !command.ConfirmTerminalSessionMutation)
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return CommandResult<BrewIngredientUsageOperationResult>.Success(
                CreateGateResult(
                    BrewIngredientUsageOperationStatus.ConfirmationRequired,
                    session,
                    package,
                    command.Unit,
                    requiresTerminalConfirmation: true,
                    warnings: warnings
                )
            );
        }

        BrewUsageProjectionEvidence? projectionEvidence = null;
        IReadOnlyList<AffectedBrewPlanImpact> affectedPlans = [];
        Guid? proposedAffectedPlanId = null;
        VerifiedUsageConfirmation? verifiedConfirmation = null;
        Guid? valuationId = null;

        if (isTracked)
        {
            var pkg = package!;
            if (pkg.CurrentAmount < command.Amount)
            {
                await transaction.RollbackCleanAsync(cancellationToken);
                return CommandResult<BrewIngredientUsageOperationResult>.Success(
                    CreateShortageResult(session, pkg, command.Amount, pkg.CurrentAmount, warnings)
                );
            }

            var effectiveChoices = command.ExplicitAffectedPlanChoices ?? [];
            var projRequest = new BrewUsageProjectionRequest(
                ownerId,
                session.Id,
                session.BrewPlanId,
                session.PlanRevisionId,
                SessionIsActive: !IsTerminalSessionStatus(session.Status),
                Unit: pkg.InitialUnit,
                OperationKind: BrewUsageProjectionOperationKind.Record,
                ExistingUsageId: null,
                ProposedPlanIngredientId: resolvedPlanIngredientId,
                ProposedAmount: command.Amount,
                PackageDeltas: [new(pkg.Id, -command.Amount)],
                ExplicitAffectedPlanChoices: effectiveChoices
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

            var evidence = projResult.Value!;

            if (command.TargetAffectedPlanId is Guid legacyTarget)
            {
                if (
                    evidence.Result.Status
                    == BrewSessionUsageProjection.UsageProjectionStatus.NeedsTargetPlanClarification
                )
                {
                    var clar = evidence.Result.Clarification!;
                    if (!clar.CandidatePlanIds.Contains(legacyTarget))
                    {
                        return await RollbackCleanAndFailAsync(
                            transaction,
                            new CommandError(
                                CommandFailureKind.InvalidRequest,
                                "TargetAffectedPlanId"
                            ),
                            cancellationToken
                        );
                    }

                    effectiveChoices = [new(clar.PoolKey, legacyTarget)];
                    projResult = await this.BuildUsageProjectionAsync(
                        projRequest with
                        {
                            ExplicitAffectedPlanChoices = effectiveChoices,
                        },
                        cancellationToken
                    );
                    if (!projResult.IsSuccess)
                    {
                        return await RollbackCleanAndFailAsync(
                            transaction,
                            projResult.Error!,
                            cancellationToken
                        );
                    }

                    evidence = projResult.Value!;
                }
                else if (
                    evidence.Result.Status == BrewSessionUsageProjection.UsageProjectionStatus.Valid
                )
                {
                    var distinctOtherIds = evidence
                        .Result.OtherPlanChanges.Select(c => c.BrewPlanId)
                        .Distinct()
                        .ToList();
                    if (distinctOtherIds.Count != 1 || distinctOtherIds[0] != legacyTarget)
                    {
                        return await RollbackCleanAndFailAsync(
                            transaction,
                            new CommandError(
                                CommandFailureKind.InvalidRequest,
                                "TargetAffectedPlanId"
                            ),
                            cancellationToken
                        );
                    }
                }
            }

            if (
                evidence.Result.Status
                == BrewSessionUsageProjection.UsageProjectionStatus.NeedsTargetPlanClarification
            )
            {
                var clar = evidence.Result.Clarification!;
                await transaction.RollbackCleanAsync(cancellationToken);
                return CommandResult<BrewIngredientUsageOperationResult>.Success(
                    CreateGateResult(
                        BrewIngredientUsageOperationStatus.ConfirmationRequired,
                        session,
                        pkg,
                        pkg.InitialUnit,
                        requiresCrossPlanConfirmation: false,
                        requiresTargetPlanClarification: true,
                        proposedAffectedPlanId: null,
                        affectedPlans: [],
                        warnings: warnings,
                        requiresSiblingConfirmation: false,
                        reservationImpactPreview: null,
                        targetPlanClarification: MapTargetPlanClarification(clar)
                    )
                );
            }

            if (evidence.Result.Status != BrewSessionUsageProjection.UsageProjectionStatus.Valid)
            {
                return await RollbackCleanAndFailAsync(
                    transaction,
                    new CommandError(CommandFailureKind.InvalidData, "ProjectionResult"),
                    cancellationToken
                );
            }

            projectionEvidence = evidence;
            affectedPlans = GroupAffectedPlans(evidence.Result);
            proposedAffectedPlanId = ResolveSingleProposedOtherPlanId(evidence.Result);

            var hasPoolCuts =
                evidence.Result.OtherPlanChanges.Count > 0
                || evidence.Result.SiblingChanges.Count > 0;

            if (!hasPoolCuts)
            {
                if (command.ConfirmedPreviewHash is not null)
                {
                    return await RollbackCleanAndFailAsync(
                        transaction,
                        new CommandError(CommandFailureKind.Conflict, "ConfirmedPreviewHash"),
                        cancellationToken
                    );
                }
            }
            else
            {
                var needsOther = evidence.Result.RequiresOtherPlanConfirmation;
                var needsSibling = evidence.Result.RequiresSiblingConfirmation;
                if (
                    (needsOther && !command.ConfirmCrossPlanReservationImpact)
                    || (needsSibling && !command.ConfirmSiblingReservationImpact)
                    || command.ConfirmedPreviewHash is null
                )
                {
                    var previewNow = BrewSessionBoilStepValidation.NormalizeUtcToMicroseconds(
                        this.timeProvider.GetUtcNow()
                    );
                    var preview = BuildReservationImpactPreview(
                        ownerId,
                        command,
                        session.Status,
                        session.ConcurrencyVersion,
                        resolvedPlanIngredientId,
                        evidence,
                        effectiveChoices,
                        previewNow,
                        previewNow + impactConfirmationLifetime
                    );
                    await transaction.RollbackCleanAsync(cancellationToken);
                    return CommandResult<BrewIngredientUsageOperationResult>.Success(
                        CreateGateResult(
                            BrewIngredientUsageOperationStatus.ConfirmationRequired,
                            session,
                            pkg,
                            pkg.InitialUnit,
                            requiresCrossPlanConfirmation: needsOther,
                            requiresTargetPlanClarification: false,
                            proposedAffectedPlanId: proposedAffectedPlanId,
                            affectedPlans: affectedPlans,
                            warnings: warnings,
                            requiresSiblingConfirmation: needsSibling,
                            reservationImpactPreview: preview,
                            targetPlanClarification: null
                        )
                    );
                }

                var (verified, refreshedPreview, confirmationError) =
                    await this.ValidateTrustedUsageConfirmationAsync(
                        ownerId,
                        command,
                        session.Status,
                        session.ConcurrencyVersion,
                        resolvedPlanIngredientId,
                        evidence,
                        effectiveChoices,
                        cancellationToken
                    );
                if (confirmationError is not null)
                {
                    return await RollbackCleanAndFailAsync(
                        transaction,
                        confirmationError,
                        cancellationToken
                    );
                }

                if (refreshedPreview is not null)
                {
                    await transaction.RollbackCleanAsync(cancellationToken);
                    return CommandResult<BrewIngredientUsageOperationResult>.Success(
                        CreateGateResult(
                            BrewIngredientUsageOperationStatus.ConfirmationRequired,
                            session,
                            pkg,
                            pkg.InitialUnit,
                            requiresCrossPlanConfirmation: needsOther,
                            requiresTargetPlanClarification: false,
                            proposedAffectedPlanId: proposedAffectedPlanId,
                            affectedPlans: affectedPlans,
                            warnings: warnings,
                            requiresSiblingConfirmation: needsSibling,
                            reservationImpactPreview: refreshedPreview,
                            targetPlanClarification: null
                        )
                    );
                }

                verifiedConfirmation = verified!;
                now = verifiedConfirmation.VerifiedAtUtc;
            }

            valuationId = await this.LoadLatestValuationIdAsync(ownerId, pkg.Id, cancellationToken);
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
        }

        var operationId = Guid.NewGuid();
        var usageId = Guid.NewGuid();
        var revisionId = Guid.NewGuid();

        var effectiveOriginalName = isTracked
            ? (command.OriginalName ?? package!.OriginalName)
            : command.OriginalName!;
        var effectiveCanonicalId = isTracked
            ? package!.CanonicalIngredientId
            : resolvedAssumedCanonicalId;
        var effectiveKind = command.IngredientKind ?? package?.IngredientKind;
        var effectiveMfg = command.ManufacturerName ?? package?.ManufacturerName;
        var effectiveCountry = command.CountryOfOrigin ?? package?.CountryOfOrigin;
        var effectiveForm = command.Form ?? package?.Form;
        var effectiveCropYear = command.CropYear ?? package?.CropYear;
        var effectiveAa = command.AlphaAcidPercent ?? package?.AlphaAcidPercent;
        var effectiveColor = command.ColorEbc ?? package?.ColorEbc;
        var effectiveExtract = command.ExtractPercent ?? package?.ExtractPercent;
        var effectiveExtractBasis = command.ExtractPercent.HasValue
            ? command.ExtractBasis
            : (command.ExtractBasis ?? package?.ExtractBasis);
        var effectiveMoisture = command.MoisturePercent ?? package?.MoisturePercent;
        var effectiveConc = command.ConcentrationPercent ?? package?.ConcentrationPercent;
        var effectiveConcBasis = command.ConcentrationPercent.HasValue
            ? command.ConcentrationBasis
            : (command.ConcentrationBasis ?? package?.ConcentrationBasis);
        var effectiveDensity = command.DensityGPerMl ?? package?.DensityGPerMl;
        var effectiveGrainState = command.GrainState ?? package?.GrainState;

        var mergedError = ValidateMergedRevisionConstraints(
            effectiveExtract,
            effectiveExtractBasis,
            effectiveConc,
            effectiveConcBasis
        );
        if (mergedError is not null)
        {
            return await RollbackCleanAndFailAsync(transaction, mergedError, cancellationToken);
        }

        if (isTracked && projectionEvidence is not null)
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
            recordUsageOperationKind,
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

        var usageRow = new BrewIngredientUsageRow
        {
            Id = usageId,
            UserId = ownerId,
            BrewSessionId = session.Id,
            BrewPlanId = session.BrewPlanId,
            PlanIngredientId = resolvedPlanIngredientId,
            InventoryItemId = package?.Id,
            CanonicalIngredientId = effectiveCanonicalId,
            StockMode = command.StockMode,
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
            OriginalName = effectiveOriginalName,
            CanonicalAtUseId = effectiveCanonicalId,
            Amount = command.Amount,
            Unit = command.Unit,
            IngredientKind = effectiveKind,
            ManufacturerName = effectiveMfg,
            CountryOfOrigin = effectiveCountry,
            Form = effectiveForm,
            CropYear = effectiveCropYear,
            AlphaAcidPercent = effectiveAa,
            ColorEbc = effectiveColor,
            ExtractPercent = effectiveExtract,
            ExtractBasis = effectiveExtractBasis,
            MoisturePercent = effectiveMoisture,
            ConcentrationPercent = effectiveConc,
            ConcentrationBasis = effectiveConcBasis,
            DensityGPerMl = effectiveDensity,
            GrainState = effectiveGrainState,
            ValuationId = valuationId,
            OccurredAt = command.OccurredAt,
            IsVoid = false,
            Notes = command.Notes,
            CreatedAt = now,
        };
        this.unitOfWork.Add(revisionRow);

        long? pkgNextVersion = null;
        decimal? remainingPkgAmount = null;
        decimal? stockDelta = null;

        if (isTracked)
        {
            var pkg = package!;
            var txId = Guid.NewGuid();
            pkg.CurrentAmount -= command.Amount;
            pkg.UpdatedAt = now;
            this.MarkUpdatedAtModified(pkg);
            pkgNextVersion = pkg.ConcurrencyVersion + 1L;
            remainingPkgAmount = pkg.CurrentAmount;
            stockDelta = -command.Amount;

            this.unitOfWork.Add(
                new InventoryTransactionRow
                {
                    Id = txId,
                    UserId = ownerId,
                    InventoryItemId = pkg.Id,
                    OperationId = operationId,
                    LineNumber = 0,
                    Kind = "BrewUsage",
                    AmountDelta = -command.Amount,
                    CorrectionOfId = null,
                    OccurredAt = command.OccurredAt,
                    Reason = $"Brew session usage: {effectiveOriginalName}",
                    CreatedAt = now,
                }
            );

            this.unitOfWork.Add(
                new UsageLedgerAllocationRow
                {
                    Id = Guid.NewGuid(),
                    UserId = ownerId,
                    UsageId = usageId,
                    InventoryItemId = pkg.Id,
                    TransactionId = txId,
                    OperationId = operationId,
                    LineNumber = 0,
                    ConsumedDelta = command.Amount,
                    Kind = "StockEffect",
                    ReversesId = null,
                    CreatedAt = now,
                }
            );
        }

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
                Kind = "IngredientUsageRecorded",
                OccurredAt = command.OccurredAt,
                Description =
                    $"Recorded {command.Amount} {command.Unit} of '{effectiveOriginalName}' ({command.StockMode}).",
                StepId = null,
                UsageId = usageId,
                MeasurementId = null,
                Metadata = null,
                CreatedAt = now,
            }
        );

        var actualDto = MapActualIngredient(usageRow, revisionRow);
        var result = new BrewIngredientUsageOperationResult(
            BrewIngredientUsageOperationStatus.Committed,
            operationId,
            session.Id,
            session.Status,
            sessionNextVersion,
            actualDto,
            VoidedUsageId: null,
            package?.Id,
            pkgNextVersion,
            remainingPkgAmount,
            stockDelta,
            command.Unit,
            MissingPhysicalAmount: null,
            AvailablePhysicalAmount: null,
            RequiresTerminalSessionConfirmation: false,
            RequiresCrossPlanConfirmation: false,
            RequiresAssociationConfirmation: false,
            RequiresTargetPlanClarification: false,
            ProposedAffectedPlanId: proposedAffectedPlanId,
            AffectedPlans: affectedPlans,
            AssociationPreview: null,
            Warnings: warnings,
            CommittedAt: now,
            WasReplayed: false
        );

        using var auditDetails = BrewSessionUsageAuditSnapshots.CreateOperationAudit(result);
        this.unitOfWork.Add(
            CreateAuditRow(
                ownerId,
                operationId,
                session.Id,
                recordUsageAuditAction,
                now,
                auditDetails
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
            cancellationToken,
            verifiedConfirmation?.ExpiresAtUtc
        );
        if (saveError is not null)
        {
            return CommandResult<BrewIngredientUsageOperationResult>.Failure(saveError);
        }

        return CommandResult<BrewIngredientUsageOperationResult>.Success(result);
    }
}
