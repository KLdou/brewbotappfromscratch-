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
    private const string startOperationKind = "BrewSessionStart";
    private const string updateMetadataOperationKind = "BrewSessionUpdateMetadata";
    private const string startStepOperationKind = "BrewSessionStepStart";
    private const string completeStepOperationKind = "BrewSessionStepComplete";
    private const string tempReachedOperationKind = "BrewSessionTemperatureReached";
    private const string correctTimingOperationKind = "BrewSessionStepCorrectTiming";

    private const string auditEntityKind = "BrewSession";
    private const string startAuditAction = "BrewSessionStarted";
    private const string updateMetadataAuditAction = "BrewSessionMetadataUpdated";
    private const string startStepAuditAction = "BrewSessionStepStarted";
    private const string completeStepAuditAction = "BrewSessionStepCompleted";
    private const string tempReachedAuditAction = "BrewSessionTemperatureReached";
    private const string correctTimingAuditAction = "BrewSessionStepTimingCorrected";

    private const string sessionStatusBrewing = "Brewing";
    private const string sessionStatusFermenting = "Fermenting";
    private const string sessionStatusPackaging = "Packaging";

    private const string stepStatusPending = "Pending";
    private const string stepStatusActive = "Active";
    private const string stepStatusCompleted = "Completed";

    private const string idempotencyUniqueConstraint = "uq_domain_operation_idempotency";
    private const string sessionOnePerPlanConstraint = "uq_brew_session_one_per_plan";

    private readonly IUnitOfWork unitOfWork;
    private readonly BrewBotDbContext dbContext;
    private readonly IBrewPlanReservationReadRepository reservationReadRepository;
    private readonly IBrewVolumeAndEquipmentCalculator volumeCalculator;
    private readonly IBrewActualResultAutoRecalculator actualResultAutoRecalculator;
    private readonly TimeProvider timeProvider;

    public BrewSessionWriteRepository(
        IUnitOfWork unitOfWork,
        BrewBotDbContext dbContext,
        IBrewPlanReservationReadRepository reservationReadRepository,
        IBrewVolumeAndEquipmentCalculator volumeCalculator,
        IBrewActualResultAutoRecalculator actualResultAutoRecalculator,
        TimeProvider timeProvider
    )
    {
        this.unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
        this.dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        this.reservationReadRepository =
            reservationReadRepository
            ?? throw new ArgumentNullException(nameof(reservationReadRepository));
        this.volumeCalculator =
            volumeCalculator ?? throw new ArgumentNullException(nameof(volumeCalculator));
        this.actualResultAutoRecalculator =
            actualResultAutoRecalculator
            ?? throw new ArgumentNullException(nameof(actualResultAutoRecalculator));
        this.timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
    }

    public async Task<CommandResult<StartBrewSessionResult>> StartSessionAsync(
        Guid ownerId,
        PreparedStartBrewSession command,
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

        await InventoryWriteLocks.AcquireIdempotencyLockAsync(
            this.dbContext,
            ownerId,
            command.IdempotencyKey,
            cancellationToken
        );

        var existingOp = await this
            .unitOfWork.GetTable<DomainOperationRow>()
            .AsNoTracking()
            .Where(op => op.UserId == ownerId && op.IdempotencyKey == command.IdempotencyKey)
            .Select(op => new
            {
                op.Id,
                op.Kind,
                op.RequestHash,
                op.Status,
                op.CommittedAt,
                op.TargetSessionId,
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (existingOp is not null)
        {
            var header = new InventoryOperationPersistence.ExistingOperation(
                existingOp.Id,
                existingOp.Kind,
                existingOp.RequestHash,
                existingOp.Status,
                existingOp.CommittedAt
            );
            var replayError = InventoryOperationPersistence.ValidateReplayHeader(
                header,
                startOperationKind,
                command.RequestHash,
                command.ExpectedPlanConcurrencyVersion
            );
            if (replayError is not null)
            {
                return await RollbackCleanAndFailAsync<StartBrewSessionResult>(
                    transaction,
                    replayError,
                    cancellationToken
                );
            }

            if (!existingOp.TargetSessionId.HasValue)
            {
                return await RollbackCleanAndFailAsync<StartBrewSessionResult>(
                    transaction,
                    new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey"),
                    cancellationToken
                );
            }

            var (ok, payload) =
                await this.LoadAndParseSingleAuditAsync<BrewSessionAuditSnapshots.SessionStartedAuditPayload>(
                    ownerId,
                    existingOp.Id,
                    existingOp.TargetSessionId.Value,
                    startAuditAction,
                    BrewSessionAuditSnapshots.TryParseSessionStartedAudit,
                    cancellationToken
                );
            if (
                !ok
                || payload is null
                || payload.SessionDetails.Metadata.BrewSessionId != existingOp.TargetSessionId.Value
                || payload.SessionDetails.Metadata.BrewPlanId != command.BrewPlanId
                || payload.SessionDetails.FrozenPlanReference.BrewPlanId != command.BrewPlanId
            )
            {
                return await RollbackCleanAndFailAsync<StartBrewSessionResult>(
                    transaction,
                    new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey"),
                    cancellationToken
                );
            }

            await transaction.RollbackCleanAsync(cancellationToken);

            return CommandResult<StartBrewSessionResult>.Success(
                new StartBrewSessionResult(
                    Started: true,
                    RequiresShortfallConfirmation: false,
                    existingOp.Id,
                    payload.SessionDetails,
                    payload.SessionConcurrencyVersion,
                    payload.PlanConcurrencyVersion,
                    payload.Coverage,
                    payload.EquipmentWarnings,
                    existingOp.CommittedAt!.Value,
                    WasReplayed: true
                )
            );
        }

        // Strict lock order: Idempotency -> OwnerPlan -> OwnerSession
        await BrewPlanWriteLocks.AcquireOwnerPlanLockAsync(
            this.dbContext,
            ownerId,
            cancellationToken
        );
        await BrewSessionWriteLocks.AcquireOwnerSessionLockAsync(
            this.dbContext,
            ownerId,
            cancellationToken
        );

        var planRow = await this
            .unitOfWork.GetTable<BrewPlanRow>()
            .SingleOrDefaultAsync(
                p => p.UserId == ownerId && p.Id == command.BrewPlanId,
                cancellationToken
            );

        if (planRow is null)
        {
            return await RollbackCleanAndFailAsync<StartBrewSessionResult>(
                transaction,
                new CommandError(CommandFailureKind.NotFound, "BrewPlanId"),
                cancellationToken
            );
        }

        if (planRow.ArchivedAt.HasValue)
        {
            return await RollbackCleanAndFailAsync<StartBrewSessionResult>(
                transaction,
                new CommandError(CommandFailureKind.Conflict, "ArchivedAt"),
                cancellationToken
            );
        }

        var isStartableStatus =
            string.Equals(planRow.Status, "Draft", StringComparison.Ordinal)
            || string.Equals(planRow.Status, "Planned", StringComparison.Ordinal);
        if (!isStartableStatus || planRow.FrozenRevisionId.HasValue)
        {
            return await RollbackCleanAndFailAsync<StartBrewSessionResult>(
                transaction,
                new CommandError(CommandFailureKind.Conflict, "Status"),
                cancellationToken
            );
        }

        if (
            planRow.ConcurrencyVersion == long.MaxValue
            || planRow.ConcurrencyVersion != command.ExpectedPlanConcurrencyVersion
        )
        {
            return await RollbackCleanAndFailAsync<StartBrewSessionResult>(
                transaction,
                new CommandError(CommandFailureKind.Conflict, "ExpectedPlanConcurrencyVersion"),
                cancellationToken
            );
        }

        var revision = await BuildStartPlanRevisionQueryable(
                this.unitOfWork.GetTable<BrewPlanRevisionRow>(),
                ownerId,
                planRow.Id,
                planRow.CurrentRevisionId
            )
            .FirstOrDefaultAsync(cancellationToken);

        if (revision is null)
        {
            return await RollbackCleanAndFailAsync<StartBrewSessionResult>(
                transaction,
                new CommandError(CommandFailureKind.InvalidData, "CurrentRevisionId"),
                cancellationToken
            );
        }

        var hasExistingSession = await this
            .unitOfWork.GetTable<BrewSessionRow>()
            .AsNoTracking()
            .Where(s => s.UserId == ownerId && s.BrewPlanId == planRow.Id)
            .AnyAsync(cancellationToken);
        if (hasExistingSession)
        {
            return await RollbackCleanAndFailAsync<StartBrewSessionResult>(
                transaction,
                new CommandError(CommandFailureKind.Conflict, "BrewPlanId"),
                cancellationToken
            );
        }

        var coverageRes = await this.reservationReadRepository.GetPlanCoverageAsync(
            ownerId,
            new BrewPlanCoverageQuery(planRow.Id, revision.Id, IncludeArchived: false),
            cancellationToken
        );
        if (!coverageRes.IsSuccess || coverageRes.Value is null)
        {
            var errKind = coverageRes.Error?.Kind switch
            {
                QueryFailureKind.InvalidData => CommandFailureKind.InvalidData,
                QueryFailureKind.InvalidRequest => CommandFailureKind.InvalidRequest,
                QueryFailureKind.AuthenticationRequired =>
                    CommandFailureKind.AuthenticationRequired,
                QueryFailureKind.PermissionDenied => CommandFailureKind.PermissionDenied,
                _ => CommandFailureKind.NotFound,
            };
            return await RollbackCleanAndFailAsync<StartBrewSessionResult>(
                transaction,
                new CommandError(errKind, coverageRes.Error?.Field ?? "BrewPlanId"),
                cancellationToken
            );
        }

        var coverage = coverageRes.Value;
        var planEquipment = await BuildPlanEquipmentSelectionQueryable(
                this.unitOfWork.GetTable<BrewPlanEquipmentRow>(),
                ownerId,
                planRow.Id,
                revision.Id
            )
            .ToListAsync(cancellationToken);

        var equipmentWarnings = await this.EvaluateEquipmentWarningsAsync(
            ownerId,
            planEquipment,
            revision.TargetVolumeMl,
            revision.TargetVolumeBasis,
            cancellationToken
        );

        var hasShortfalls =
            coverage.ShortfallLineCount > 0
            || coverage.Lines.Any(l => l.PhysicalBackingShortfallAmount > 0m);
        if (hasShortfalls && !command.ConfirmStartWithShortfalls)
        {
            await transaction.RollbackCleanAsync(cancellationToken);

            return CommandResult<StartBrewSessionResult>.Success(
                new StartBrewSessionResult(
                    Started: false,
                    RequiresShortfallConfirmation: true,
                    OperationId: null,
                    SessionDetails: null,
                    SessionConcurrencyVersion: null,
                    PlanConcurrencyVersion: planRow.ConcurrencyVersion,
                    Coverage: coverage,
                    EquipmentWarnings: equipmentWarnings,
                    CommittedAt: null,
                    WasReplayed: false
                )
            );
        }

        var planSteps = await BuildPlanStepsForCloneQueryable(
                this.unitOfWork.GetTable<BrewPlanStepRow>(),
                ownerId,
                planRow.Id,
                revision.Id
            )
            .ToListAsync(cancellationToken);

        var now = InventoryAuditJson.TruncateToUtcMicroseconds(this.timeProvider.GetUtcNow());
        var startedAt = command.StartedAt.HasValue
            ? InventoryAuditJson.TruncateToUtcMicroseconds(command.StartedAt.Value)
            : now;
        var operationId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();

        var stepIdMap = planSteps.ToDictionary(s => s.Id, _ => Guid.NewGuid());
        var scheduleNodes = planSteps
            .Select(s => new BrewSessionStepScheduler.StepScheduleNode(
                stepIdMap[s.Id],
                s.ParentStepId.HasValue && stepIdMap.TryGetValue(s.ParentStepId.Value, out var pNew)
                    ? pNew
                    : null,
                s.Position,
                stepStatusPending,
                s.DurationSeconds,
                s.RelativeOffsetSeconds,
                null,
                null,
                null,
                null
            ))
            .ToList();

        var initialEstimates = BrewSessionStepScheduler
            .ComputeInitialEstimates(startedAt, scheduleNodes)
            .ToDictionary(e => e.StepId);

        var clonedSteps = new List<BrewSessionStepRow>(planSteps.Count);
        foreach (var ps in planSteps)
        {
            var newId = stepIdMap[ps.Id];
            Guid? newParentId =
                ps.ParentStepId.HasValue
                && stepIdMap.TryGetValue(ps.ParentStepId.Value, out var pNew)
                    ? pNew
                    : null;
            var est = initialEstimates[newId];
            clonedSteps.Add(
                new BrewSessionStepRow
                {
                    Id = newId,
                    UserId = ownerId,
                    BrewSessionId = sessionId,
                    BrewPlanId = planRow.Id,
                    PlanRevisionId = revision.Id,
                    PlanStepId = ps.Id,
                    ParentStepId = newParentId,
                    Kind = ps.Kind,
                    NameSnapshot = ps.Name,
                    Position = ps.Position,
                    Status = stepStatusPending,
                    EstimatedStartAt = est.EstimatedStartAt,
                    EstimatedEndAt = est.EstimatedEndAt,
                    ActualStartAt = null,
                    ActualEndAt = null,
                    ConfirmedAt = null,
                    Notes = null,
                    CreatedAt = now,
                    UpdatedAt = now,
                    ConcurrencyVersion = 1L,
                }
            );
        }

        List<List<BrewSessionStepRow>> stepWaves = [];
        if (clonedSteps.Count > 0 && !TryBuildTopologicalStepWaves(clonedSteps, out stepWaves))
        {
            return await RollbackCleanAndFailAsync<StartBrewSessionResult>(
                transaction,
                new CommandError(CommandFailureKind.InvalidData, "PlanSteps"),
                cancellationToken
            );
        }

        // Phase 1: Insert Prepared operation + freeze BrewPlan (NOT DEFERRABLE FK from BrewSession -> frozen_revision_id)
        var opRow = InventoryOperationPersistence.CreateOperationRow(
            operationId,
            ownerId,
            startOperationKind,
            command.IdempotencyKey,
            command.RequestHash,
            now
        );
        opRow.Status = "Prepared";
        opRow.CommittedAt = null;
        opRow.TargetPlanId = planRow.Id;
        opRow.TargetSessionId = null;
        this.unitOfWork.Add(opRow);

        planRow.Status = "Started";
        planRow.FrozenRevisionId = revision.Id;
        planRow.FrozenAt = now;
        planRow.UpdatedAt = now;
        var nextPlanVersion = this.AdvancePlanRowVersion(
            planRow,
            command.ExpectedPlanConcurrencyVersion
        );

        var saveErr = await this.SaveWithExceptionMappingAsync(
            "ExpectedPlanConcurrencyVersion",
            cancellationToken
        );
        if (saveErr is not null)
        {
            return CommandResult<StartBrewSessionResult>.Failure(saveErr);
        }

        // Phase 2: Insert BrewSession row at ConcurrencyVersion = 1L
        var sessionRow = new BrewSessionRow
        {
            Id = sessionId,
            UserId = ownerId,
            BrewPlanId = planRow.Id,
            PlanRevisionId = revision.Id,
            Name = command.Name,
            Status = sessionStatusBrewing,
            StartedAt = startedAt,
            CompletedAt = null,
            CancelledAt = null,
            RemindersEnabled = true,
            CurrentCalculationId = null,
            InternalNotes = command.InternalNotes,
            PublicNotes = command.PublicNotes,
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1L,
            ArchivedAt = null,
        };
        this.unitOfWork.Add(sessionRow);

        saveErr = await this.SaveWithExceptionMappingAsync(
            "ExpectedPlanConcurrencyVersion",
            cancellationToken
        );
        if (saveErr is not null)
        {
            return CommandResult<StartBrewSessionResult>.Failure(saveErr);
        }

        // Phase 3: Clone BrewPlanSteps into BrewSessionSteps in topological depth waves
        if (stepWaves.Count > 0)
        {
            foreach (var wave in stepWaves)
            {
                this.unitOfWork.AddRange(wave);
                saveErr = await this.SaveWithExceptionMappingAsync(
                    "ExpectedPlanConcurrencyVersion",
                    cancellationToken
                );
                if (saveErr is not null)
                {
                    return CommandResult<StartBrewSessionResult>.Failure(saveErr);
                }
            }
        }

        // Phase 4: BrewEvent + DomainAudit + Commit DomainOperation with TargetSessionId
        var startEvent = new BrewEventRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            BrewSessionId = sessionId,
            OperationId = operationId,
            Kind = "SessionStarted",
            OccurredAt = startedAt,
            Description = $"Brew session started from plan '{planRow.Name}'.",
            StepId = null,
            UsageId = null,
            MeasurementId = null,
            Metadata = null,
            CreatedAt = now,
        };
        this.unitOfWork.Add(startEvent);

        var actualSteps = clonedSteps
            .OrderBy(s => s.Position)
            .ThenBy(s => s.Id)
            .Select(s => new BrewSessionActualStep(
                s.Id,
                s.PlanStepId,
                s.ParentStepId,
                s.Kind,
                s.NameSnapshot,
                s.Position,
                s.Status,
                s.EstimatedStartAt,
                s.EstimatedEndAt,
                s.ActualStartAt,
                s.ActualEndAt,
                s.ConfirmedAt,
                s.Notes
            ))
            .ToList();
        var sessionDetails = BuildDetailsDto(
            sessionRow,
            revision.Id,
            revision.RevisionNumber,
            revision.NameSnapshot,
            [],
            actualSteps
        );
        var updatedCoverage = coverage with { PlanStatus = "Started", IsFrozen = true };

        using var auditDoc = BrewSessionAuditSnapshots.CreateSessionStartedAudit(
            sessionDetails,
            sessionConcurrencyVersion: 1L,
            planConcurrencyVersion: nextPlanVersion,
            updatedCoverage,
            equipmentWarnings
        );
        var auditRow = CreateAuditRow(
            ownerId,
            operationId,
            sessionId,
            startAuditAction,
            auditDoc,
            now
        );
        this.unitOfWork.Add(auditRow);

        opRow.Status = InventoryOperationPersistence.OperationStatusCommitted;
        opRow.CommittedAt = now;
        opRow.TargetSessionId = sessionId;

        using (this.dbContext.SuppressConcurrencyVersionAdvance())
        {
            var opEntry = this.dbContext.Entry(opRow);
            if (opEntry.State != EntityState.Detached)
            {
                opEntry.Property(nameof(DomainOperationRow.Status)).IsModified = true;
                opEntry.Property(nameof(DomainOperationRow.CommittedAt)).IsModified = true;
                opEntry.Property(nameof(DomainOperationRow.TargetSessionId)).IsModified = true;
            }

            saveErr = await this.CommitWithExceptionMappingAsync(
                transaction,
                "ExpectedPlanConcurrencyVersion",
                cancellationToken
            );
            if (saveErr is not null)
            {
                return CommandResult<StartBrewSessionResult>.Failure(saveErr);
            }
        }

        this.DetachIfTracked(auditRow);
        this.DetachIfTracked(startEvent);

        return CommandResult<StartBrewSessionResult>.Success(
            new StartBrewSessionResult(
                Started: true,
                RequiresShortfallConfirmation: false,
                operationId,
                sessionDetails,
                SessionConcurrencyVersion: 1L,
                PlanConcurrencyVersion: nextPlanVersion,
                updatedCoverage,
                equipmentWarnings,
                now,
                WasReplayed: false
            )
        );
    }

    public async Task<CommandResult<UpdateBrewSessionMetadataResult>> UpdateSessionMetadataAsync(
        Guid ownerId,
        PreparedUpdateBrewSessionMetadata command,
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

        await InventoryWriteLocks.AcquireIdempotencyLockAsync(
            this.dbContext,
            ownerId,
            command.IdempotencyKey,
            cancellationToken
        );

        var existingOp = await InventoryOperationPersistence.LookupExistingOperationAsync(
            this.unitOfWork,
            ownerId,
            command.IdempotencyKey,
            cancellationToken
        );
        if (existingOp is not null)
        {
            var replayError = InventoryOperationPersistence.ValidateReplayHeader(
                existingOp,
                updateMetadataOperationKind,
                command.RequestHash,
                command.ExpectedConcurrencyVersion
            );
            if (replayError is not null)
            {
                return await RollbackCleanAndFailAsync<UpdateBrewSessionMetadataResult>(
                    transaction,
                    replayError,
                    cancellationToken
                );
            }

            var (ok, payload) =
                await this.LoadAndParseSingleAuditAsync<BrewSessionAuditSnapshots.MetadataUpdatedAuditPayload>(
                    ownerId,
                    existingOp.Id,
                    command.BrewSessionId,
                    updateMetadataAuditAction,
                    BrewSessionAuditSnapshots.TryParseMetadataUpdatedAudit,
                    cancellationToken
                );
            if (
                !ok
                || payload is null
                || payload.SessionDetails.Metadata.BrewSessionId != command.BrewSessionId
            )
            {
                return await RollbackCleanAndFailAsync<UpdateBrewSessionMetadataResult>(
                    transaction,
                    new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey"),
                    cancellationToken
                );
            }

            await transaction.RollbackCleanAsync(cancellationToken);

            return CommandResult<UpdateBrewSessionMetadataResult>.Success(
                new UpdateBrewSessionMetadataResult(
                    existingOp.Id,
                    payload.SessionDetails,
                    payload.SessionConcurrencyVersion,
                    existingOp.CommittedAt!.Value,
                    WasReplayed: true
                )
            );
        }

        await BrewSessionWriteLocks.AcquireOwnerSessionLockAsync(
            this.dbContext,
            ownerId,
            cancellationToken
        );

        var (sessionRow, sessionErr) = await this.LoadOwnedSessionForUpdateAsync(
            ownerId,
            command.BrewSessionId,
            command.ExpectedConcurrencyVersion,
            requireActiveStatus: false,
            "ExpectedConcurrencyVersion",
            cancellationToken
        );
        if (sessionErr is not null)
        {
            return await RollbackCleanAndFailAsync<UpdateBrewSessionMetadataResult>(
                transaction,
                sessionErr,
                cancellationToken
            );
        }

        var revision = await this.LoadFrozenRevisionAsNoTrackingAsync(
            ownerId,
            sessionRow!.BrewPlanId,
            sessionRow.PlanRevisionId,
            cancellationToken
        );
        if (revision is null)
        {
            return await RollbackCleanAndFailAsync<UpdateBrewSessionMetadataResult>(
                transaction,
                new CommandError(CommandFailureKind.InvalidData, "PlanRevisionId"),
                cancellationToken
            );
        }

        var (usages, usageErr) = await this.LoadActiveUsagesForSessionDetailsAsync(
            ownerId,
            sessionRow.Id,
            sessionRow.BrewPlanId,
            sessionRow.PlanRevisionId,
            cancellationToken
        );
        if (usageErr is not null)
        {
            return await RollbackCleanAndFailAsync<UpdateBrewSessionMetadataResult>(
                transaction,
                usageErr,
                cancellationToken
            );
        }

        var steps = await this.LoadStepsAsNoTrackingAsync(
            ownerId,
            sessionRow.Id,
            sessionRow.BrewPlanId,
            sessionRow.PlanRevisionId,
            cancellationToken
        );

        var now = InventoryAuditJson.TruncateToUtcMicroseconds(this.timeProvider.GetUtcNow());
        var operationId = Guid.NewGuid();

        if (command.Name.IsSpecified)
        {
            sessionRow.Name = command.Name.Value;
        }

        if (command.InternalNotes.IsSpecified)
        {
            sessionRow.InternalNotes = command.InternalNotes.Value;
        }

        if (command.PublicNotes.IsSpecified)
        {
            sessionRow.PublicNotes = command.PublicNotes.Value;
        }

        sessionRow.UpdatedAt = now;
        var nextVersion = this.AdvanceSessionRowVersion(
            sessionRow,
            command.ExpectedConcurrencyVersion
        );

        var opRow = InventoryOperationPersistence.CreateOperationRow(
            operationId,
            ownerId,
            updateMetadataOperationKind,
            command.IdempotencyKey,
            command.RequestHash,
            now
        );
        opRow.TargetPlanId = sessionRow.BrewPlanId;
        opRow.TargetSessionId = sessionRow.Id;
        this.unitOfWork.Add(opRow);

        var metaEvent = new BrewEventRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            BrewSessionId = sessionRow.Id,
            OperationId = operationId,
            Kind = "SessionMetadataUpdated",
            OccurredAt = now,
            Description = "Brew session name/notes updated.",
            CreatedAt = now,
        };
        this.unitOfWork.Add(metaEvent);

        var details = BuildDetailsDto(
            sessionRow,
            revision.Id,
            revision.RevisionNumber,
            revision.NameSnapshot,
            usages!,
            steps
        );

        using var auditDoc = BrewSessionAuditSnapshots.CreateMetadataUpdatedAudit(
            details,
            nextVersion
        );
        var auditRow = CreateAuditRow(
            ownerId,
            operationId,
            sessionRow.Id,
            updateMetadataAuditAction,
            auditDoc,
            now
        );
        this.unitOfWork.Add(auditRow);

        var saveErr = await this.CommitWithExceptionMappingAsync(
            transaction,
            "ExpectedConcurrencyVersion",
            cancellationToken
        );
        if (saveErr is not null)
        {
            return CommandResult<UpdateBrewSessionMetadataResult>.Failure(saveErr);
        }

        this.DetachIfTracked(auditRow);
        this.DetachIfTracked(metaEvent);

        return CommandResult<UpdateBrewSessionMetadataResult>.Success(
            new UpdateBrewSessionMetadataResult(
                operationId,
                details,
                nextVersion,
                now,
                WasReplayed: false
            )
        );
    }
}
