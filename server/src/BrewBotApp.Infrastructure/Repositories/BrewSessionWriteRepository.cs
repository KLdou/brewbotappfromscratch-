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

public sealed class BrewSessionWriteRepository : IBrewSessionWriteRepository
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
    private readonly TimeProvider timeProvider;

    public BrewSessionWriteRepository(
        IUnitOfWork unitOfWork,
        BrewBotDbContext dbContext,
        IBrewPlanReservationReadRepository reservationReadRepository,
        IBrewVolumeAndEquipmentCalculator volumeCalculator,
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

        await using var transaction = await this.unitOfWork.BeginTransactionAsync(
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
                return CommandResult<StartBrewSessionResult>.Failure(replayError);
            }

            if (!existingOp.TargetSessionId.HasValue)
            {
                return CommandResult<StartBrewSessionResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey")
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
            if (!ok || payload is null)
            {
                return CommandResult<StartBrewSessionResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey")
                );
            }

            await transaction.CommitAsync(cancellationToken);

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
            return CommandResult<StartBrewSessionResult>.Failure(
                new CommandError(CommandFailureKind.NotFound, "BrewPlanId")
            );
        }

        if (planRow.ArchivedAt.HasValue)
        {
            return CommandResult<StartBrewSessionResult>.Failure(
                new CommandError(CommandFailureKind.Conflict, "ArchivedAt")
            );
        }

        var isStartableStatus =
            string.Equals(planRow.Status, "Draft", StringComparison.Ordinal)
            || string.Equals(planRow.Status, "Planned", StringComparison.Ordinal);
        if (!isStartableStatus || planRow.FrozenRevisionId.HasValue)
        {
            return CommandResult<StartBrewSessionResult>.Failure(
                new CommandError(CommandFailureKind.Conflict, "Status")
            );
        }

        if (
            planRow.ConcurrencyVersion == long.MaxValue
            || planRow.ConcurrencyVersion != command.ExpectedPlanConcurrencyVersion
        )
        {
            return CommandResult<StartBrewSessionResult>.Failure(
                new CommandError(CommandFailureKind.Conflict, "ExpectedPlanConcurrencyVersion")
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
            return CommandResult<StartBrewSessionResult>.Failure(
                new CommandError(CommandFailureKind.InvalidData, "CurrentRevisionId")
            );
        }

        var hasExistingSession = await this
            .unitOfWork.GetTable<BrewSessionRow>()
            .AsNoTracking()
            .Where(s => s.UserId == ownerId && s.BrewPlanId == planRow.Id)
            .AnyAsync(cancellationToken);
        if (hasExistingSession)
        {
            return CommandResult<StartBrewSessionResult>.Failure(
                new CommandError(CommandFailureKind.Conflict, "BrewPlanId")
            );
        }

        var coverageRes = await this.reservationReadRepository.GetPlanCoverageAsync(
            ownerId,
            new BrewPlanCoverageQuery(planRow.Id, revision.Id, IncludeArchived: false),
            cancellationToken
        );
        if (!coverageRes.IsSuccess || coverageRes.Value is null)
        {
            var errKind =
                coverageRes.Error?.Kind == QueryFailureKind.InvalidData
                    ? CommandFailureKind.InvalidData
                    : CommandFailureKind.NotFound;
            return CommandResult<StartBrewSessionResult>.Failure(
                new CommandError(errKind, coverageRes.Error?.Field ?? "BrewPlanId")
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
            await transaction.CommitAsync(cancellationToken);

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

        if (clonedSteps.Count > 0)
        {
            var waves = BuildTopologicalStepWaves(clonedSteps);
            foreach (var wave in waves)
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
        this.unitOfWork.Add(
            CreateAuditRow(ownerId, operationId, sessionId, startAuditAction, auditDoc, now)
        );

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

        await using var transaction = await this.unitOfWork.BeginTransactionAsync(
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
                return CommandResult<UpdateBrewSessionMetadataResult>.Failure(replayError);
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
            if (!ok || payload is null)
            {
                return CommandResult<UpdateBrewSessionMetadataResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey")
                );
            }

            await transaction.CommitAsync(cancellationToken);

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
            return CommandResult<UpdateBrewSessionMetadataResult>.Failure(sessionErr);
        }

        var revision = await this.LoadFrozenRevisionAsNoTrackingAsync(
            ownerId,
            sessionRow!.BrewPlanId,
            sessionRow.PlanRevisionId,
            cancellationToken
        );
        if (revision is null)
        {
            return CommandResult<UpdateBrewSessionMetadataResult>.Failure(
                new CommandError(CommandFailureKind.InvalidData, "PlanRevisionId")
            );
        }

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

        this.unitOfWork.Add(
            new BrewEventRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewSessionId = sessionRow.Id,
                OperationId = operationId,
                Kind = "SessionMetadataUpdated",
                OccurredAt = now,
                Description = "Brew session name/notes updated.",
                CreatedAt = now,
            }
        );

        var usages = await this.LoadActiveUsagesForSessionDetailsAsync(
            ownerId,
            sessionRow.Id,
            sessionRow.BrewPlanId,
            sessionRow.PlanRevisionId,
            cancellationToken
        );
        var steps = await this.LoadStepsAsNoTrackingAsync(
            ownerId,
            sessionRow.Id,
            sessionRow.BrewPlanId,
            sessionRow.PlanRevisionId,
            cancellationToken
        );

        var details = BuildDetailsDto(
            sessionRow,
            revision.Id,
            revision.RevisionNumber,
            revision.NameSnapshot,
            usages,
            steps
        );

        using var auditDoc = BrewSessionAuditSnapshots.CreateMetadataUpdatedAudit(
            details,
            nextVersion
        );
        this.unitOfWork.Add(
            CreateAuditRow(
                ownerId,
                operationId,
                sessionRow.Id,
                updateMetadataAuditAction,
                auditDoc,
                now
            )
        );

        var saveErr = await this.CommitWithExceptionMappingAsync(
            transaction,
            "ExpectedConcurrencyVersion",
            cancellationToken
        );
        if (saveErr is not null)
        {
            return CommandResult<UpdateBrewSessionMetadataResult>.Failure(saveErr);
        }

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

    public async Task<CommandResult<BrewSessionStepTransitionResult>> StartStepAsync(
        Guid ownerId,
        PreparedStartBrewSessionStep command,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidateOwner(ownerId);
        ArgumentNullException.ThrowIfNull(command);

        await using var transaction = await this.unitOfWork.BeginTransactionAsync(
            cancellationToken
        );

        var replayResult = await this.TryReplayStepTransitionAsync(
            ownerId,
            command.IdempotencyKey,
            startStepOperationKind,
            command.RequestHash,
            command.ExpectedSessionConcurrencyVersion,
            command.BrewSessionId,
            startStepAuditAction,
            transaction,
            cancellationToken
        );
        if (replayResult is not null)
        {
            return replayResult;
        }

        await BrewSessionWriteLocks.AcquireOwnerSessionLockAsync(
            this.dbContext,
            ownerId,
            cancellationToken
        );

        var (sessionRow, sessionErr) = await this.LoadOwnedSessionForUpdateAsync(
            ownerId,
            command.BrewSessionId,
            command.ExpectedSessionConcurrencyVersion,
            requireActiveStatus: true,
            "ExpectedSessionConcurrencyVersion",
            cancellationToken
        );
        if (sessionErr is not null)
        {
            return CommandResult<BrewSessionStepTransitionResult>.Failure(sessionErr);
        }

        var stepRows = await this.LoadStepsForUpdateAsync(
            ownerId,
            sessionRow!.Id,
            sessionRow.BrewPlanId,
            sessionRow.PlanRevisionId,
            cancellationToken
        );
        var targetStep = stepRows.SingleOrDefault(s => s.Id == command.StepId);
        if (targetStep is null)
        {
            return CommandResult<BrewSessionStepTransitionResult>.Failure(
                new CommandError(CommandFailureKind.NotFound, "StepId")
            );
        }

        if (
            targetStep.ConcurrencyVersion == long.MaxValue
            || (
                command.ExpectedStepConcurrencyVersion.HasValue
                && targetStep.ConcurrencyVersion != command.ExpectedStepConcurrencyVersion.Value
            )
        )
        {
            return CommandResult<BrewSessionStepTransitionResult>.Failure(
                new CommandError(CommandFailureKind.Conflict, "ExpectedStepConcurrencyVersion")
            );
        }

        if (!string.Equals(targetStep.Status, stepStatusPending, StringComparison.Ordinal))
        {
            return CommandResult<BrewSessionStepTransitionResult>.Failure(
                new CommandError(CommandFailureKind.Conflict, "Status")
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
        targetStep.EstimatedStartAt ??= actualStart;
        if (
            targetStep.PlanStepId.HasValue
            && planStepMap.TryGetValue(targetStep.PlanStepId.Value, out var targetPlanStep)
            && targetPlanStep.DurationSeconds.HasValue
        )
        {
            targetStep.EstimatedEndAt = actualStart.AddSeconds(
                targetPlanStep.DurationSeconds.Value
            );
        }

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

        await using var transaction = await this.unitOfWork.BeginTransactionAsync(
            cancellationToken
        );

        var replayResult = await this.TryReplayStepTransitionAsync(
            ownerId,
            command.IdempotencyKey,
            completeStepOperationKind,
            command.RequestHash,
            command.ExpectedSessionConcurrencyVersion,
            command.BrewSessionId,
            completeStepAuditAction,
            transaction,
            cancellationToken
        );
        if (replayResult is not null)
        {
            return replayResult;
        }

        await BrewSessionWriteLocks.AcquireOwnerSessionLockAsync(
            this.dbContext,
            ownerId,
            cancellationToken
        );

        var (sessionRow, sessionErr) = await this.LoadOwnedSessionForUpdateAsync(
            ownerId,
            command.BrewSessionId,
            command.ExpectedSessionConcurrencyVersion,
            requireActiveStatus: true,
            "ExpectedSessionConcurrencyVersion",
            cancellationToken
        );
        if (sessionErr is not null)
        {
            return CommandResult<BrewSessionStepTransitionResult>.Failure(sessionErr);
        }

        var stepRows = await this.LoadStepsForUpdateAsync(
            ownerId,
            sessionRow!.Id,
            sessionRow.BrewPlanId,
            sessionRow.PlanRevisionId,
            cancellationToken
        );
        var targetStep = stepRows.SingleOrDefault(s => s.Id == command.StepId);
        if (targetStep is null)
        {
            return CommandResult<BrewSessionStepTransitionResult>.Failure(
                new CommandError(CommandFailureKind.NotFound, "StepId")
            );
        }

        if (
            targetStep.ConcurrencyVersion == long.MaxValue
            || (
                command.ExpectedStepConcurrencyVersion.HasValue
                && targetStep.ConcurrencyVersion != command.ExpectedStepConcurrencyVersion.Value
            )
        )
        {
            return CommandResult<BrewSessionStepTransitionResult>.Failure(
                new CommandError(CommandFailureKind.Conflict, "ExpectedStepConcurrencyVersion")
            );
        }

        var canComplete =
            string.Equals(targetStep.Status, stepStatusActive, StringComparison.Ordinal)
            || string.Equals(targetStep.Status, stepStatusPending, StringComparison.Ordinal);
        if (!canComplete)
        {
            return CommandResult<BrewSessionStepTransitionResult>.Failure(
                new CommandError(CommandFailureKind.Conflict, "Status")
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
            return CommandResult<BrewSessionStepTransitionResult>.Failure(
                new CommandError(CommandFailureKind.InvalidRequest, "OccurredAt")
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

        await using var transaction = await this.unitOfWork.BeginTransactionAsync(
            cancellationToken
        );

        var replayResult = await this.TryReplayStepTransitionAsync(
            ownerId,
            command.IdempotencyKey,
            tempReachedOperationKind,
            command.RequestHash,
            command.ExpectedSessionConcurrencyVersion,
            command.BrewSessionId,
            tempReachedAuditAction,
            transaction,
            cancellationToken
        );
        if (replayResult is not null)
        {
            return replayResult;
        }

        await BrewSessionWriteLocks.AcquireOwnerSessionLockAsync(
            this.dbContext,
            ownerId,
            cancellationToken
        );

        var (sessionRow, sessionErr) = await this.LoadOwnedSessionForUpdateAsync(
            ownerId,
            command.BrewSessionId,
            command.ExpectedSessionConcurrencyVersion,
            requireActiveStatus: true,
            "ExpectedSessionConcurrencyVersion",
            cancellationToken
        );
        if (sessionErr is not null)
        {
            return CommandResult<BrewSessionStepTransitionResult>.Failure(sessionErr);
        }

        var stepRows = await this.LoadStepsForUpdateAsync(
            ownerId,
            sessionRow!.Id,
            sessionRow.BrewPlanId,
            sessionRow.PlanRevisionId,
            cancellationToken
        );
        var targetStep = stepRows.SingleOrDefault(s => s.Id == command.StepId);
        if (targetStep is null)
        {
            return CommandResult<BrewSessionStepTransitionResult>.Failure(
                new CommandError(CommandFailureKind.NotFound, "StepId")
            );
        }

        if (
            targetStep.ConcurrencyVersion == long.MaxValue
            || (
                command.ExpectedStepConcurrencyVersion.HasValue
                && targetStep.ConcurrencyVersion != command.ExpectedStepConcurrencyVersion.Value
            )
        )
        {
            return CommandResult<BrewSessionStepTransitionResult>.Failure(
                new CommandError(CommandFailureKind.Conflict, "ExpectedStepConcurrencyVersion")
            );
        }

        var canReach =
            string.Equals(targetStep.Status, stepStatusActive, StringComparison.Ordinal)
            || string.Equals(targetStep.Status, stepStatusPending, StringComparison.Ordinal);
        if (!canReach)
        {
            return CommandResult<BrewSessionStepTransitionResult>.Failure(
                new CommandError(CommandFailureKind.Conflict, "Status")
            );
        }

        var now = InventoryAuditJson.TruncateToUtcMicroseconds(this.timeProvider.GetUtcNow());
        var reachedAt = command.ReachedAt.HasValue
            ? InventoryAuditJson.TruncateToUtcMicroseconds(command.ReachedAt.Value)
            : now;
        if (targetStep.ActualStartAt.HasValue && reachedAt < targetStep.ActualStartAt.Value)
        {
            return CommandResult<BrewSessionStepTransitionResult>.Failure(
                new CommandError(CommandFailureKind.InvalidRequest, "ReachedAt")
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
            ? $"Target temperature {command.ReportedTemperatureC.Value.ToString("0.##", CultureInfo.InvariantCulture)}°C reached on step '{targetStep.NameSnapshot}'."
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
                nextSibling.EstimatedStartAt = reachedAt;
                if (
                    nextSibling.PlanStepId.HasValue
                    && planStepMap.TryGetValue(nextSibling.PlanStepId.Value, out var nextPlanStep)
                    && nextPlanStep.DurationSeconds.HasValue
                )
                {
                    nextSibling.EstimatedEndAt = reachedAt.AddSeconds(
                        nextPlanStep.DurationSeconds.Value
                    );
                }
                else
                {
                    nextSibling.EstimatedEndAt = null;
                }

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

        await using var transaction = await this.unitOfWork.BeginTransactionAsync(
            cancellationToken
        );

        var replayResult = await this.TryReplayStepTransitionAsync(
            ownerId,
            command.IdempotencyKey,
            correctTimingOperationKind,
            command.RequestHash,
            command.ExpectedSessionConcurrencyVersion,
            command.BrewSessionId,
            correctTimingAuditAction,
            transaction,
            cancellationToken
        );
        if (replayResult is not null)
        {
            return replayResult;
        }

        await BrewSessionWriteLocks.AcquireOwnerSessionLockAsync(
            this.dbContext,
            ownerId,
            cancellationToken
        );

        var (sessionRow, sessionErr) = await this.LoadOwnedSessionForUpdateAsync(
            ownerId,
            command.BrewSessionId,
            command.ExpectedSessionConcurrencyVersion,
            requireActiveStatus: false,
            "ExpectedSessionConcurrencyVersion",
            cancellationToken
        );
        if (sessionErr is not null)
        {
            return CommandResult<BrewSessionStepTransitionResult>.Failure(sessionErr);
        }

        var stepRows = await this.LoadStepsForUpdateAsync(
            ownerId,
            sessionRow!.Id,
            sessionRow.BrewPlanId,
            sessionRow.PlanRevisionId,
            cancellationToken
        );
        var targetStep = stepRows.SingleOrDefault(s => s.Id == command.StepId);
        if (targetStep is null)
        {
            return CommandResult<BrewSessionStepTransitionResult>.Failure(
                new CommandError(CommandFailureKind.NotFound, "StepId")
            );
        }

        if (
            targetStep.ConcurrencyVersion == long.MaxValue
            || (
                command.ExpectedStepConcurrencyVersion.HasValue
                && targetStep.ConcurrencyVersion != command.ExpectedStepConcurrencyVersion.Value
            )
        )
        {
            return CommandResult<BrewSessionStepTransitionResult>.Failure(
                new CommandError(CommandFailureKind.Conflict, "ExpectedStepConcurrencyVersion")
            );
        }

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
            return CommandResult<BrewSessionStepTransitionResult>.Failure(
                new CommandError(CommandFailureKind.Conflict, "Status")
            );
        }

        if (isActiveStep && command.ActualEndAt.IsSpecified)
        {
            return CommandResult<BrewSessionStepTransitionResult>.Failure(
                new CommandError(CommandFailureKind.Conflict, "Status")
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
            return CommandResult<BrewSessionStepTransitionResult>.Failure(
                new CommandError(CommandFailureKind.InvalidRequest, "ActualEndAt")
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
            targetStep.EstimatedEndAt = newStart.Value.AddSeconds(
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
            return CommandResult<BrewSessionStepTransitionResult>.Failure(replayError);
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
        if (!ok || payload is null)
        {
            return CommandResult<BrewSessionStepTransitionResult>.Failure(
                new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey")
            );
        }

        await transaction.CommitAsync(cancellationToken);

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
            if (
                stepRows.Any(s =>
                    modifiedStepIds.Contains(s.Id) && s.ConcurrencyVersion == long.MaxValue
                )
            )
            {
                return CommandResult<BrewSessionStepTransitionResult>.Failure(
                    new CommandError(CommandFailureKind.Conflict, "ExpectedStepConcurrencyVersion")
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
            this.unitOfWork.Add(
                CreateAuditRow(ownerId, operationId, sessionRow.Id, auditAction, auditDoc, now)
            );

            var saveErr = await this.CommitWithExceptionMappingAsync(
                transaction,
                "ExpectedSessionConcurrencyVersion",
                cancellationToken
            );
            if (saveErr is not null)
            {
                return CommandResult<BrewSessionStepTransitionResult>.Failure(saveErr);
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

    private async Task<(
        BrewSessionRow? Session,
        CommandError? Error
    )> LoadOwnedSessionForUpdateAsync(
        Guid ownerId,
        Guid brewSessionId,
        long expectedConcurrencyVersion,
        bool requireActiveStatus,
        string versionErrorField,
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

        if (requireActiveStatus && !IsActiveSessionStatus(session.Status))
        {
            return (null, new CommandError(CommandFailureKind.Conflict, "Status"));
        }

        if (
            session.ConcurrencyVersion == long.MaxValue
            || session.ConcurrencyVersion != expectedConcurrencyVersion
        )
        {
            return (null, new CommandError(CommandFailureKind.Conflict, versionErrorField));
        }

        return (session, null);
    }

    internal static IQueryable<PlanRevisionStartProjection> BuildStartPlanRevisionQueryable(
        IQueryable<BrewPlanRevisionRow> revisions,
        Guid ownerId,
        Guid brewPlanId,
        Guid revisionId
    ) =>
        revisions
            .AsNoTracking()
            .Where(r => r.UserId == ownerId && r.BrewPlanId == brewPlanId && r.Id == revisionId)
            .Select(r => new PlanRevisionStartProjection
            {
                Id = r.Id,
                RevisionNumber = r.RevisionNumber,
                NameSnapshot = r.NameSnapshot,
                TargetVolumeMl = r.TargetVolumeMl,
                TargetVolumeBasis = r.TargetVolumeBasis,
            });

    internal static IQueryable<PlanEquipmentSelectionProjection> BuildPlanEquipmentSelectionQueryable(
        IQueryable<BrewPlanEquipmentRow> planEquipment,
        Guid ownerId,
        Guid brewPlanId,
        Guid planRevisionId
    ) =>
        planEquipment
            .AsNoTracking()
            .Where(e =>
                e.UserId == ownerId
                && e.BrewPlanId == brewPlanId
                && e.PlanRevisionId == planRevisionId
            )
            .OrderBy(e => e.Role)
            .ThenBy(e => e.Id)
            .Select(e => new PlanEquipmentSelectionProjection
            {
                EquipmentId = e.EquipmentId,
                Role = e.Role,
            });

    internal static IQueryable<PlanStepCloneProjection> BuildPlanStepsForCloneQueryable(
        IQueryable<BrewPlanStepRow> planSteps,
        Guid ownerId,
        Guid brewPlanId,
        Guid planRevisionId
    ) =>
        planSteps
            .AsNoTracking()
            .Where(s =>
                s.UserId == ownerId
                && s.BrewPlanId == brewPlanId
                && s.PlanRevisionId == planRevisionId
            )
            .OrderBy(s => s.Position)
            .ThenBy(s => s.Id)
            .Select(s => new PlanStepCloneProjection
            {
                Id = s.Id,
                ParentStepId = s.ParentStepId,
                Kind = s.Kind,
                Name = s.Name,
                Position = s.Position,
                DurationSeconds = s.DurationSeconds,
                RelativeOffsetSeconds = s.RelativeOffsetSeconds,
            });

    internal static IQueryable<BrewSessionProgressReadRepository.FrozenRevisionProjection> BuildFrozenRevisionQueryable(
        IQueryable<BrewPlanRevisionRow> revisions,
        Guid ownerId,
        Guid brewPlanId,
        Guid planRevisionId
    ) =>
        revisions
            .AsNoTracking()
            .Where(r => r.UserId == ownerId && r.BrewPlanId == brewPlanId && r.Id == planRevisionId)
            .Select(r => new BrewSessionProgressReadRepository.FrozenRevisionProjection
            {
                Id = r.Id,
                RevisionNumber = r.RevisionNumber,
                NameSnapshot = r.NameSnapshot,
            });

    internal static IQueryable<SessionStepDetailsProjection> BuildSessionStepDetailsQueryable(
        IQueryable<BrewSessionStepRow> steps,
        Guid ownerId,
        Guid brewSessionId,
        Guid brewPlanId,
        Guid planRevisionId
    ) =>
        steps
            .AsNoTracking()
            .Where(s =>
                s.UserId == ownerId
                && s.BrewSessionId == brewSessionId
                && s.BrewPlanId == brewPlanId
                && s.PlanRevisionId == planRevisionId
            )
            .OrderBy(s => s.Position)
            .ThenBy(s => s.Id)
            .Select(s => new SessionStepDetailsProjection
            {
                Id = s.Id,
                PlanStepId = s.PlanStepId,
                ParentStepId = s.ParentStepId,
                Kind = s.Kind,
                NameSnapshot = s.NameSnapshot,
                Position = s.Position,
                Status = s.Status,
                EstimatedStartAt = s.EstimatedStartAt,
                EstimatedEndAt = s.EstimatedEndAt,
                ActualStartAt = s.ActualStartAt,
                ActualEndAt = s.ActualEndAt,
                ConfirmedAt = s.ConfirmedAt,
                Notes = s.Notes,
            });

    internal static IQueryable<ActiveUsageRowProjection> BuildActiveUsagesQueryable(
        IQueryable<BrewIngredientUsageRow> usages,
        IQueryable<BrewUsageRevisionRow> revisions,
        Guid ownerId,
        Guid brewSessionId,
        Guid brewPlanId,
        Guid planRevisionId
    ) =>
        usages
            .AsNoTracking()
            .Where(row =>
                row.UserId == ownerId
                && row.BrewSessionId == brewSessionId
                && row.BrewPlanId == brewPlanId
                && row.PlanRevisionId == planRevisionId
                && row.CurrentRevisionId != null
            )
            .Select(row => new ActiveUsageRowProjection
            {
                UsageId = row.Id,
                PlanIngredientId = row.PlanIngredientId,
                InventoryItemId = row.InventoryItemId,
                StockMode = row.StockMode,
                Rev = revisions
                    .Where(rev =>
                        rev.UserId == ownerId
                        && rev.BrewSessionId == brewSessionId
                        && rev.UsageId == row.Id
                        && rev.Id == row.CurrentRevisionId
                    )
                    .Select(rev => new ActiveUsageRevisionProjection
                    {
                        Id = rev.Id,
                        RevisionNumber = rev.RevisionNumber,
                        IsVoid = rev.IsVoid,
                        OriginalName = rev.OriginalName,
                        CanonicalAtUseId = rev.CanonicalAtUseId,
                        Amount = rev.Amount,
                        Unit = rev.Unit,
                        IngredientKind = rev.IngredientKind,
                        ManufacturerName = rev.ManufacturerName,
                        CountryOfOrigin = rev.CountryOfOrigin,
                        Form = rev.Form,
                        CropYear = rev.CropYear,
                        AlphaAcidPercent = rev.AlphaAcidPercent,
                        ColorEbc = rev.ColorEbc,
                        ExtractPercent = rev.ExtractPercent,
                        ExtractBasis = rev.ExtractBasis,
                        MoisturePercent = rev.MoisturePercent,
                        ConcentrationPercent = rev.ConcentrationPercent,
                        ConcentrationBasis = rev.ConcentrationBasis,
                        DensityGPerMl = rev.DensityGPerMl,
                        GrainState = rev.GrainState,
                        OccurredAt = rev.OccurredAt,
                        CreatedAt = rev.CreatedAt,
                        Notes = rev.Notes,
                    })
                    .FirstOrDefault(),
            });

    private Task<BrewSessionProgressReadRepository.FrozenRevisionProjection?> LoadFrozenRevisionAsNoTrackingAsync(
        Guid ownerId,
        Guid brewPlanId,
        Guid planRevisionId,
        CancellationToken cancellationToken
    ) =>
        BuildFrozenRevisionQueryable(
                this.unitOfWork.GetTable<BrewPlanRevisionRow>(),
                ownerId,
                brewPlanId,
                planRevisionId
            )
            .FirstOrDefaultAsync(cancellationToken);

    private Task<List<BrewSessionStepRow>> LoadStepsForUpdateAsync(
        Guid ownerId,
        Guid brewSessionId,
        Guid brewPlanId,
        Guid planRevisionId,
        CancellationToken cancellationToken
    ) =>
        this
            .unitOfWork.GetTable<BrewSessionStepRow>()
            .Where(s =>
                s.UserId == ownerId
                && s.BrewSessionId == brewSessionId
                && s.BrewPlanId == brewPlanId
                && s.PlanRevisionId == planRevisionId
            )
            .OrderBy(s => s.Position)
            .ThenBy(s => s.Id)
            .ToListAsync(cancellationToken);

    private async Task<List<BrewSessionActualStep>> LoadStepsAsNoTrackingAsync(
        Guid ownerId,
        Guid brewSessionId,
        Guid brewPlanId,
        Guid planRevisionId,
        CancellationToken cancellationToken
    )
    {
        var rows = await BuildSessionStepDetailsQueryable(
                this.unitOfWork.GetTable<BrewSessionStepRow>(),
                ownerId,
                brewSessionId,
                brewPlanId,
                planRevisionId
            )
            .ToListAsync(cancellationToken);

        return rows.Select(s => new BrewSessionActualStep(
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
    }

    private async Task<
        IReadOnlyDictionary<Guid, BrewSessionProgressReadRepository.PlanStepTargetProjection>
    > LoadPlanStepTargetMapAsync(
        Guid ownerId,
        Guid brewPlanId,
        Guid planRevisionId,
        CancellationToken cancellationToken
    )
    {
        var rows = await BrewSessionProgressReadRepository
            .BuildPlanStepsQueryable(
                this.unitOfWork.GetTable<BrewPlanStepRow>(),
                ownerId,
                brewPlanId,
                planRevisionId
            )
            .ToListAsync(cancellationToken);
        return rows.ToDictionary(p => p.PlanStepId);
    }

    private async Task<List<BrewSessionActualIngredient>> LoadActiveUsagesForSessionDetailsAsync(
        Guid ownerId,
        Guid brewSessionId,
        Guid brewPlanId,
        Guid planRevisionId,
        CancellationToken cancellationToken
    )
    {
        var rows = await BuildActiveUsagesQueryable(
                this.unitOfWork.GetTable<BrewIngredientUsageRow>(),
                this.unitOfWork.GetTable<BrewUsageRevisionRow>(),
                ownerId,
                brewSessionId,
                brewPlanId,
                planRevisionId
            )
            .ToListAsync(cancellationToken);

        var items = new List<BrewSessionActualIngredient>(rows.Count);
        foreach (var row in rows)
        {
            if (row.Rev is null || row.Rev.IsVoid)
            {
                continue;
            }

            items.Add(
                new BrewSessionActualIngredient(
                    row.UsageId,
                    row.Rev.Id,
                    row.Rev.RevisionNumber,
                    row.PlanIngredientId,
                    row.InventoryItemId,
                    row.StockMode,
                    row.Rev.OriginalName,
                    row.Rev.CanonicalAtUseId,
                    row.Rev.Amount,
                    row.Rev.Unit,
                    row.Rev.IngredientKind,
                    row.Rev.ManufacturerName,
                    row.Rev.CountryOfOrigin,
                    row.Rev.Form,
                    row.Rev.CropYear,
                    row.Rev.AlphaAcidPercent,
                    row.Rev.ColorEbc,
                    row.Rev.ExtractPercent,
                    row.Rev.ExtractBasis,
                    row.Rev.MoisturePercent,
                    row.Rev.ConcentrationPercent,
                    row.Rev.ConcentrationBasis,
                    row.Rev.DensityGPerMl,
                    row.Rev.GrainState,
                    row.Rev.OccurredAt,
                    row.Rev.CreatedAt,
                    row.Rev.Notes
                )
            );
        }

        return items
            .OrderBy(i => i.OccurredAt ?? DateTimeOffset.MaxValue)
            .ThenBy(i => i.UsageId)
            .ToList();
    }

    private async Task<IReadOnlyList<BrewPlanEquipmentWarning>> EvaluateEquipmentWarningsAsync(
        Guid ownerId,
        IReadOnlyList<PlanEquipmentSelectionProjection> planEquipment,
        decimal? plannedVolumeMl,
        string? plannedVolumeBasis,
        CancellationToken cancellationToken
    )
    {
        if (planEquipment.Count == 0)
        {
            return [];
        }

        var eqIds = planEquipment.Select(e => e.EquipmentId).Distinct().ToArray();
        var eqRows = await BrewPlanAdaptationReadRepository
            .BuildEquipmentCandidatesQueryable(
                this.unitOfWork.GetTable<EquipmentRow>(),
                ownerId,
                eqIds
            )
            .ToListAsync(cancellationToken);

        var openUses = await BrewPlanAdaptationReadRepository
            .BuildOpenEquipmentOccupanciesQueryable(
                this.unitOfWork.GetTable<BrewEquipmentUseRow>(),
                this.unitOfWork.GetTable<BrewSessionRow>(),
                ownerId,
                eqIds
            )
            .ToListAsync(cancellationToken);

        var occMap = openUses
            .GroupBy(u => u.EquipmentId)
            .ToDictionary(
                g => g.Key,
                g =>
                    (IReadOnlyList<BrewPlanEquipmentOccupancyRead>)
                        g.Select(u => new BrewPlanEquipmentOccupancyRead(
                                u.BrewSessionId,
                                u.BrewSessionName,
                                u.BrewPlanId
                            ))
                            .ToList()
            );

        var candById = new Dictionary<Guid, BrewPlanEquipmentCandidateRead>(eqRows.Count);
        foreach (var eq in eqRows)
        {
            occMap.TryGetValue(eq.EquipmentId, out var occs);
            candById[eq.EquipmentId] = new BrewPlanEquipmentCandidateRead(
                eq.EquipmentId,
                eq.Kind,
                eq.Name,
                eq.OperationalStatus,
                eq.StatusNote,
                eq.CapacityMl,
                eq.WorkingMinMl,
                eq.WorkingRecommendedMl,
                eq.WorkingMaxMl,
                eq.FermentationMaxMl,
                eq.BoilOffMlPerHour,
                eq.IsArchived,
                eq.Powers,
                occs ?? []
            );
        }

        var warnings = new List<BrewPlanEquipmentWarning>();
        var evalPairs =
            new List<(Guid EquipmentId, string Role, BrewPlanEquipmentCandidateRead Candidate)>();
        foreach (var eq in planEquipment)
        {
            if (candById.TryGetValue(eq.EquipmentId, out var cand))
            {
                if (cand.IsArchived)
                {
                    warnings.Add(
                        new BrewPlanEquipmentWarning(
                            eq.EquipmentId,
                            eq.Role,
                            cand.Name,
                            "EquipmentArchived",
                            $"Equipment '{cand.Name}' is archived; replace or unarchive before brewing.",
                            null,
                            null,
                            null,
                            plannedVolumeMl
                        )
                    );
                }

                evalPairs.Add((eq.EquipmentId, eq.Role, cand));
            }
        }

        if (evalPairs.Count > 0)
        {
            warnings.AddRange(
                BrewPlanEquipmentWarningsEvaluator.Evaluate(
                    evalPairs,
                    plannedVolumeMl,
                    plannedVolumeBasis,
                    this.volumeCalculator
                )
            );
        }

        return warnings;
    }

    private static BrewSessionDetails BuildDetailsDto(
        BrewSessionRow session,
        Guid revisionId,
        int revisionNumber,
        string revisionNameSnapshot,
        IReadOnlyList<BrewSessionActualIngredient> actualIngredients,
        IReadOnlyList<BrewSessionActualStep> steps
    ) =>
        new(
            new BrewSessionSummary(
                session.Id,
                session.BrewPlanId,
                session.PlanRevisionId,
                session.Name,
                session.Status,
                session.StartedAt,
                session.CompletedAt,
                session.CancelledAt,
                session.CreatedAt,
                session.UpdatedAt,
                session.ArchivedAt
            ),
            new BrewSessionFrozenPlanReference(
                session.BrewPlanId,
                revisionId,
                revisionNumber,
                revisionNameSnapshot
            ),
            actualIngredients,
            steps,
            session.RemindersEnabled,
            session.InternalNotes,
            session.PublicNotes
        );

    private static List<List<BrewSessionStepRow>> BuildTopologicalStepWaves(
        IReadOnlyList<BrewSessionStepRow> steps
    )
    {
        var waves = new List<List<BrewSessionStepRow>>();
        var placed = new HashSet<Guid>();
        var remaining = steps.ToList();

        while (remaining.Count > 0)
        {
            var wave = new List<BrewSessionStepRow>();
            var nextRemaining = new List<BrewSessionStepRow>();
            foreach (var step in remaining)
            {
                if (!step.ParentStepId.HasValue || placed.Contains(step.ParentStepId.Value))
                {
                    wave.Add(step);
                }
                else
                {
                    nextRemaining.Add(step);
                }
            }

            if (wave.Count == 0)
            {
                waves.Add(nextRemaining);
                break;
            }

            foreach (var step in wave)
            {
                placed.Add(step.Id);
            }

            waves.Add(wave);
            remaining = nextRemaining;
        }

        return waves;
    }

    private static JsonDocument? CreateTemperatureMetadata(decimal? reportedTemperatureC)
    {
        if (!reportedTemperatureC.HasValue)
        {
            return null;
        }

        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteNumber("reportedTemperatureC", reportedTemperatureC.Value);
            writer.WriteEndObject();
        }

        return JsonDocument.Parse(stream.ToArray());
    }

    private static JsonDocument CreateTimingCorrectionMetadata(
        DateTimeOffset? previousStart,
        DateTimeOffset? previousEnd,
        DateTimeOffset? newStart,
        DateTimeOffset? newEnd,
        string? reason
    )
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            WriteOptionalDateTimeOffset(writer, "previousActualStartAt", previousStart);
            WriteOptionalDateTimeOffset(writer, "previousActualEndAt", previousEnd);
            WriteOptionalDateTimeOffset(writer, "newActualStartAt", newStart);
            WriteOptionalDateTimeOffset(writer, "newActualEndAt", newEnd);
            if (reason is null)
            {
                writer.WriteNull("reason");
            }
            else
            {
                writer.WriteString("reason", reason);
            }

            writer.WriteEndObject();
        }

        return JsonDocument.Parse(stream.ToArray());
    }

    private static void WriteOptionalDateTimeOffset(
        Utf8JsonWriter writer,
        string propertyName,
        DateTimeOffset? value
    )
    {
        if (value.HasValue)
        {
            writer.WriteString(
                propertyName,
                InventoryAuditJson
                    .TruncateToUtcMicroseconds(value.Value)
                    .ToString("O", CultureInfo.InvariantCulture)
            );
        }
        else
        {
            writer.WriteNull(propertyName);
        }
    }

    private static bool IsActiveSessionStatus(string status) =>
        string.Equals(status, sessionStatusBrewing, StringComparison.Ordinal)
        || string.Equals(status, sessionStatusFermenting, StringComparison.Ordinal)
        || string.Equals(status, sessionStatusPackaging, StringComparison.Ordinal);

    private long AdvancePlanRowVersion(BrewPlanRow row, long expectedConcurrencyVersion)
    {
        var nextVersion = checked(expectedConcurrencyVersion + 1L);
        var entry = this.dbContext.Entry(row);
        if (entry.State != EntityState.Detached)
        {
            entry.Property(nameof(BrewPlanRow.UpdatedAt)).IsModified = true;
        }
        else
        {
            row.ConcurrencyVersion = nextVersion;
        }

        return nextVersion;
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

    private long AdvanceStepRowVersion(BrewSessionStepRow row)
    {
        var nextVersion = checked(row.ConcurrencyVersion + 1L);
        var entry = this.dbContext.Entry(row);
        if (entry.State != EntityState.Detached)
        {
            entry.Property(nameof(BrewSessionStepRow.UpdatedAt)).IsModified = true;
        }
        else
        {
            row.ConcurrencyVersion = nextVersion;
        }

        return nextVersion;
    }

    private static DomainAuditRow CreateAuditRow(
        Guid ownerId,
        Guid operationId,
        Guid entityId,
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
            EntityId = entityId,
            Action = action,
            Details = details,
            CreatedAt = now,
        };

    private async Task<(bool Ok, T? Parsed)> LoadAndParseSingleAuditAsync<T>(
        Guid ownerId,
        Guid operationId,
        Guid? entityId,
        string action,
        InventoryOperationPersistence.AuditDocumentParser<T> parser,
        CancellationToken cancellationToken
    )
    {
        var query = this
            .unitOfWork.GetTable<DomainAuditRow>()
            .AsNoTracking()
            .Where(a =>
                a.UserId == ownerId
                && a.OperationId == operationId
                && a.EntityKind == auditEntityKind
                && a.Action == action
            );

        if (entityId.HasValue)
        {
            query = query.Where(a => a.EntityId == entityId.Value);
        }

        var auditDocs = await query.Select(a => a.Details).ToListAsync(cancellationToken);

        try
        {
            if (auditDocs.Count != 1 || !parser(auditDocs[0], out var parsed))
            {
                return (false, default);
            }

            return (true, parsed);
        }
        finally
        {
            foreach (var doc in auditDocs)
            {
                doc?.Dispose();
            }
        }
    }

    private Task<CommandError?> SaveWithExceptionMappingAsync(
        string concurrencyErrorField,
        CancellationToken cancellationToken
    ) =>
        this.ExecuteWithExceptionMappingAsync(
            () => this.unitOfWork.SaveChangesAsync(cancellationToken),
            concurrencyErrorField
        );

    private Task<CommandError?> CommitWithExceptionMappingAsync(
        IUnitOfWorkTransaction transaction,
        string concurrencyErrorField,
        CancellationToken cancellationToken
    ) =>
        this.ExecuteWithExceptionMappingAsync(
            () => transaction.CommitAsync(cancellationToken),
            concurrencyErrorField
        );

    private async Task<CommandError?> ExecuteWithExceptionMappingAsync(
        Func<Task> action,
        string concurrencyErrorField
    )
    {
        try
        {
            await action();
            return null;
        }
        catch (DbUpdateConcurrencyException)
        {
            return new CommandError(CommandFailureKind.Conflict, concurrencyErrorField);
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
            return new CommandError(CommandFailureKind.Conflict, "IdempotencyKey");
        }
        catch (DbUpdateException exception)
            when (exception.GetBaseException()
                    is PostgresException
                    {
                        SqlState: PostgresErrorCodes.UniqueViolation,
                        ConstraintName: sessionOnePerPlanConstraint
                    }
            )
        {
            return new CommandError(CommandFailureKind.Conflict, "BrewPlanId");
        }
        catch (DbUpdateException exception)
            when (exception.GetBaseException()
                    is PostgresException { SqlState: PostgresErrorCodes.ForeignKeyViolation } pgEx
            )
        {
            var field = pgEx.ConstraintName switch
            {
                var c when c is not null && c.Contains("brew_plan", StringComparison.Ordinal) =>
                    "BrewPlanId",
                _ => "BrewSessionId",
            };
            return new CommandError(CommandFailureKind.NotFound, field);
        }
    }

    private static void ValidateOwner(Guid ownerId)
    {
        if (ownerId == Guid.Empty)
        {
            throw new ArgumentException("Owner id must not be empty.", nameof(ownerId));
        }
    }

    internal sealed class PlanRevisionStartProjection
    {
        public Guid Id { get; init; }
        public int RevisionNumber { get; init; }
        public string NameSnapshot { get; init; } = string.Empty;
        public decimal? TargetVolumeMl { get; init; }
        public string? TargetVolumeBasis { get; init; }
    }

    internal sealed class PlanEquipmentSelectionProjection
    {
        public Guid EquipmentId { get; init; }
        public string Role { get; init; } = string.Empty;
    }

    internal sealed class PlanStepCloneProjection
    {
        public Guid Id { get; init; }
        public Guid? ParentStepId { get; init; }
        public string Kind { get; init; } = string.Empty;
        public string Name { get; init; } = string.Empty;
        public int Position { get; init; }
        public int? DurationSeconds { get; init; }
        public int? RelativeOffsetSeconds { get; init; }
    }

    internal sealed class SessionStepDetailsProjection
    {
        public Guid Id { get; init; }
        public Guid? PlanStepId { get; init; }
        public Guid? ParentStepId { get; init; }
        public string Kind { get; init; } = string.Empty;
        public string NameSnapshot { get; init; } = string.Empty;
        public int Position { get; init; }
        public string Status { get; init; } = string.Empty;
        public DateTimeOffset? EstimatedStartAt { get; init; }
        public DateTimeOffset? EstimatedEndAt { get; init; }
        public DateTimeOffset? ActualStartAt { get; init; }
        public DateTimeOffset? ActualEndAt { get; init; }
        public DateTimeOffset? ConfirmedAt { get; init; }
        public string? Notes { get; init; }
    }

    internal sealed class ActiveUsageRowProjection
    {
        public Guid UsageId { get; init; }
        public Guid? PlanIngredientId { get; init; }
        public Guid? InventoryItemId { get; init; }
        public string StockMode { get; init; } = string.Empty;
        public ActiveUsageRevisionProjection? Rev { get; init; }
    }

    internal sealed class ActiveUsageRevisionProjection
    {
        public Guid Id { get; init; }
        public int RevisionNumber { get; init; }
        public bool IsVoid { get; init; }
        public string OriginalName { get; init; } = string.Empty;
        public Guid? CanonicalAtUseId { get; init; }
        public decimal Amount { get; init; }
        public string Unit { get; init; } = string.Empty;
        public string? IngredientKind { get; init; }
        public string? ManufacturerName { get; init; }
        public string? CountryOfOrigin { get; init; }
        public string? Form { get; init; }
        public int? CropYear { get; init; }
        public decimal? AlphaAcidPercent { get; init; }
        public decimal? ColorEbc { get; init; }
        public decimal? ExtractPercent { get; init; }
        public string? ExtractBasis { get; init; }
        public decimal? MoisturePercent { get; init; }
        public decimal? ConcentrationPercent { get; init; }
        public string? ConcentrationBasis { get; init; }
        public decimal? DensityGPerMl { get; init; }
        public string? GrainState { get; init; }
        public DateTimeOffset? OccurredAt { get; init; }
        public DateTimeOffset CreatedAt { get; init; }
        public string? Notes { get; init; }
    }
}
