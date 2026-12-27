using System.Globalization;
using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.BrewSessions.Commands;
using BrewBotApp.Application.BrewSessions.Models.Commands;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed partial class BrewSessionBoilStepWriteRepository(
    IUnitOfWork unitOfWork,
    BrewBotDbContext dbContext,
    IBrewSessionBoilStepConfirmationContext confirmationContext,
    IBrewActualResultAutoRecalculator actualResultAutoRecalculator,
    TimeProvider? timeProvider = null
) : IBrewSessionBoilStepWriteRepository
{
    private const string operationKind = "BrewSessionBoilStepChange";
    private const string eventKind = "BoilStepSelectionChanged";
    private const string auditEntityKind = "BrewSession";
    private const string idempotencyUniqueConstraint = "uq_domain_operation_idempotency";

    private readonly IUnitOfWork unitOfWork =
        unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
    private readonly BrewBotDbContext dbContext =
        dbContext ?? throw new ArgumentNullException(nameof(dbContext));
    private readonly IBrewSessionBoilStepConfirmationContext confirmationContext =
        confirmationContext ?? throw new ArgumentNullException(nameof(confirmationContext));
    private readonly IBrewActualResultAutoRecalculator actualResultAutoRecalculator =
        actualResultAutoRecalculator
        ?? throw new ArgumentNullException(nameof(actualResultAutoRecalculator));
    private readonly TimeProvider timeProvider = timeProvider ?? TimeProvider.System;

    public async Task<CommandResult<BrewSessionBoilStepResult>> ChangeBoilStepAsync(
        Guid ownerId,
        PreparedChangeBrewSessionBoilStep command,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidateOwner(ownerId);
        ArgumentNullException.ThrowIfNull(command);

        await using var transaction = await this.BeginCleanTransactionAsync(cancellationToken);

        await InventoryWriteLocks.AcquireIdempotencyLockAsync(
            this.dbContext,
            ownerId,
            command.Command.IdempotencyKey,
            cancellationToken
        );

        var existingOp = await BuildExistingOperationQueryable(
                this.unitOfWork.GetTable<DomainOperationRow>(),
                ownerId,
                command.Command.IdempotencyKey
            )
            .SingleOrDefaultAsync(cancellationToken);

        if (existingOp is not null)
        {
            if (
                !string.Equals(
                    existingOp.Status,
                    InventoryOperationPersistence.OperationStatusCommitted,
                    StringComparison.Ordinal
                )
                || !string.Equals(existingOp.Kind, operationKind, StringComparison.Ordinal)
                || !string.Equals(
                    existingOp.RequestHash,
                    command.RequestHash,
                    StringComparison.Ordinal
                )
                || existingOp.TargetSessionId != command.Command.BrewSessionId
            )
            {
                await transaction.RollbackCleanAsync(cancellationToken);
                return CommandResult<BrewSessionBoilStepResult>.Failure(
                    new CommandError(CommandFailureKind.Conflict, "IdempotencyKey")
                );
            }

            if (
                existingOp.CommittedAt is null
                || command.Command.ExpectedSessionConcurrencyVersion == long.MaxValue
            )
            {
                await transaction.RollbackCleanAsync(cancellationToken);
                return CommandResult<BrewSessionBoilStepResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey")
                );
            }

            var (replayPayload, replayError) = await this.LoadAndVerifyReplayAsync(
                ownerId,
                existingOp.Id,
                existingOp.CommittedAt.Value,
                command.Command,
                cancellationToken
            );
            await transaction.RollbackCleanAsync(cancellationToken);

            return replayError is not null
                ? CommandResult<BrewSessionBoilStepResult>.Failure(replayError)
                : CommandResult<BrewSessionBoilStepResult>.Success(replayPayload!);
        }

        await BrewSessionWriteLocks.AcquireOwnerSessionLockAsync(
            this.dbContext,
            ownerId,
            cancellationToken
        );

        var (session, sessionError) = await this.LoadOwnedSessionForBoilStepChangeAsync(
            ownerId,
            command.Command.BrewSessionId,
            command.Command.ExpectedSessionConcurrencyVersion,
            cancellationToken
        );
        if (sessionError is not null)
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return CommandResult<BrewSessionBoilStepResult>.Failure(sessionError);
        }

        var stepIds = new List<Guid>(2) { command.Command.StepId };
        if (session!.BoilStepId.HasValue && session.BoilStepId.Value != command.Command.StepId)
        {
            stepIds.Add(session.BoilStepId.Value);
        }

        var loadedSteps = await BuildOwnedStepsBatchQueryable(
                this.unitOfWork.GetTable<BrewSessionStepRow>(),
                ownerId,
                session.Id,
                stepIds
            )
            .ToListAsync(cancellationToken);

        var stepsById = new Dictionary<Guid, OwnedBoilStepProjection>(loadedSteps.Count);
        foreach (var step in loadedSteps)
        {
            if (!stepsById.TryAdd(step.StepId, step))
            {
                await transaction.RollbackCleanAsync(cancellationToken);
                return CommandResult<BrewSessionBoilStepResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidData, "BoilStepId")
                );
            }
        }

        var isSet = string.Equals(command.Command.Action, "Set", StringComparison.Ordinal);
        if (!stepsById.TryGetValue(command.Command.StepId, out var targetStep))
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            if (
                !isSet
                && session.BoilStepId.HasValue
                && session.BoilStepId.Value == command.Command.StepId
            )
            {
                return CommandResult<BrewSessionBoilStepResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidData, "BoilStepId")
                );
            }

            return CommandResult<BrewSessionBoilStepResult>.Failure(
                new CommandError(CommandFailureKind.NotFound, "StepId")
            );
        }

        OwnedBoilStepProjection? currentStep = null;
        if (session.BoilStepId.HasValue)
        {
            if (
                !stepsById.TryGetValue(session.BoilStepId.Value, out currentStep)
                || !IsStepProjectionValid(
                    currentStep,
                    ownerId,
                    session.Id,
                    session.BrewPlanId,
                    session.PlanRevisionId,
                    requireTimedKind: true
                )
            )
            {
                await transaction.RollbackCleanAsync(cancellationToken);
                return CommandResult<BrewSessionBoilStepResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidData, "BoilStepId")
                );
            }
        }

        if (
            !IsStepProjectionValid(
                targetStep,
                ownerId,
                session.Id,
                session.BrewPlanId,
                session.PlanRevisionId,
                requireTimedKind: false
            )
        )
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return CommandResult<BrewSessionBoilStepResult>.Failure(
                new CommandError(CommandFailureKind.InvalidData, "BoilStepId")
            );
        }

        if (targetStep.ConcurrencyVersion != command.Command.ExpectedStepConcurrencyVersion)
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return CommandResult<BrewSessionBoilStepResult>.Failure(
                new CommandError(CommandFailureKind.Conflict, "ExpectedStepConcurrencyVersion")
            );
        }

        if (isSet)
        {
            if (
                !string.Equals(targetStep.Kind, "Timed", StringComparison.Ordinal)
                || !BrewSessionBoilStepValidation.IsSelectableBoilStepStatus(targetStep.Status)
            )
            {
                await transaction.RollbackCleanAsync(cancellationToken);
                return CommandResult<BrewSessionBoilStepResult>.Failure(
                    new CommandError(CommandFailureKind.Conflict, "StepId")
                );
            }

            if (currentStep is not null)
            {
                if (currentStep.StepId == targetStep.StepId)
                {
                    await transaction.RollbackCleanAsync(cancellationToken);
                    return CommandResult<BrewSessionBoilStepResult>.Failure(
                        new CommandError(CommandFailureKind.Conflict, "StepId")
                    );
                }
            }
            else if (command.Command.ConfirmedPreviewHash is not null)
            {
                await transaction.RollbackCleanAsync(cancellationToken);
                return CommandResult<BrewSessionBoilStepResult>.Failure(
                    new CommandError(CommandFailureKind.Conflict, "ConfirmedPreviewHash")
                );
            }
        }
        else if (currentStep is null || currentStep.StepId != targetStep.StepId)
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return CommandResult<BrewSessionBoilStepResult>.Failure(
                new CommandError(CommandFailureKind.Conflict, "StepId")
            );
        }

        var previousSnapshot = currentStep is not null ? BuildSnapshot(currentStep) : null;
        var proposedSnapshot = isSet ? BuildSnapshot(targetStep) : null;
        var requiresConfirmation = currentStep is not null;

        DateTimeOffset now;
        VerifiedBoilStepConfirmation? verifiedConfirmation = null;
        IReadOnlyList<string>? consequenceCodes = null;

        if (requiresConfirmation)
        {
            var consequences = BrewSessionBoilStepValidation.BuildConsequences(
                command.Command.Action,
                session.CurrentCalculationId,
                proposedSnapshot
            );
            consequenceCodes = BrewSessionBoilStepValidation.BuildConsequenceCodes(
                command.Command.Action,
                session.CurrentCalculationId,
                proposedSnapshot
            );

            if (command.Command.ConfirmedPreviewHash is null)
            {
                now = BrewSessionBoilStepValidation.NormalizeUtcToMicroseconds(
                    this.timeProvider.GetUtcNow()
                );
                if (now > DateTimeOffset.MaxValue - confirmationLifetime)
                {
                    await transaction.RollbackCleanAsync(cancellationToken);
                    return CommandResult<BrewSessionBoilStepResult>.Failure(
                        new CommandError(CommandFailureKind.Conflict, "ConfirmedPreviewHash")
                    );
                }

                var issuedAtUtc = now;
                var expiresAtUtc = issuedAtUtc + confirmationLifetime;
                var previewHash = BrewSessionBoilStepHash.ComputePreviewHash(
                    ownerId,
                    command.Command,
                    session.ConcurrencyVersion,
                    session.BrewPlanId,
                    session.PlanRevisionId,
                    previousSnapshot!,
                    proposedSnapshot,
                    session.CurrentCalculationId,
                    consequenceCodes,
                    issuedAtUtc,
                    expiresAtUtc
                );

                await transaction.RollbackCleanAsync(cancellationToken);
                var preview = new BrewSessionBoilStepPreview(
                    previousSnapshot!,
                    proposedSnapshot,
                    session.CurrentCalculationId,
                    consequences,
                    issuedAtUtc,
                    expiresAtUtc,
                    previewHash
                );
                return CommandResult<BrewSessionBoilStepResult>.Success(
                    new BrewSessionBoilStepResult(
                        session.Id,
                        session.ConcurrencyVersion,
                        command.Command.Action,
                        targetStep.StepId,
                        previousSnapshot,
                        previousSnapshot,
                        Committed: false,
                        WasReplayed: false,
                        OperationId: null,
                        CommittedAt: null,
                        Preview: preview
                    )
                );
            }

            var (verified, confirmationError) = await this.ValidateTrustedConfirmationAsync(
                ownerId,
                command,
                session.ConcurrencyVersion,
                session.BrewPlanId,
                session.PlanRevisionId,
                previousSnapshot!,
                proposedSnapshot,
                session.CurrentCalculationId,
                consequenceCodes,
                cancellationToken
            );
            if (confirmationError is not null)
            {
                await transaction.RollbackCleanAsync(cancellationToken);
                return CommandResult<BrewSessionBoilStepResult>.Failure(confirmationError);
            }

            verifiedConfirmation = verified!;
            now = verifiedConfirmation.VerifiedAtUtc;
        }
        else
        {
            now = BrewSessionBoilStepValidation.NormalizeUtcToMicroseconds(
                this.timeProvider.GetUtcNow()
            );
        }

        var operationId = Guid.NewGuid();
        var nextSessionVersion = checked(session.ConcurrencyVersion + 1L);
        var previousCalculationId = session.CurrentCalculationId;

        var operation = InventoryOperationPersistence.CreateOperationRow(
            operationId,
            ownerId,
            operationKind,
            command.Command.IdempotencyKey,
            command.RequestHash,
            now
        );
        operation.TargetSessionId = session.Id;
        if (verifiedConfirmation is not null)
        {
            operation.ConfirmedAt = verifiedConfirmation.ConfirmedAtUtc;
            operation.ConfirmedPreviewHash = verifiedConfirmation.PreviewHash;
            operation.ConfirmationSourceMessageId = verifiedConfirmation.SourceMessageId;
            operation.ConfirmationCallbackDigest = verifiedConfirmation.CallbackDigestCopy;
        }

        var brewEvent = new BrewEventRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            BrewSessionId = session.Id,
            OperationId = operationId,
            Kind = eventKind,
            OccurredAt = now,
            Description = string.Format(
                CultureInfo.InvariantCulture,
                "{0} boil step selection ({1}).",
                isSet ? "Set" : "Cleared",
                targetStep.NameSnapshot
            ),
            StepId = targetStep.StepId,
            CreatedAt = now,
        };

        var result = new BrewSessionBoilStepResult(
            session.Id,
            nextSessionVersion,
            command.Command.Action,
            targetStep.StepId,
            previousSnapshot,
            proposedSnapshot,
            Committed: true,
            WasReplayed: false,
            OperationId: operationId,
            CommittedAt: now,
            Preview: null
        );

        var audit = new DomainAuditRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            OperationId = operationId,
            EntityKind = auditEntityKind,
            EntityId = session.Id,
            Action = operationKind,
            Details = BrewSessionBoilStepAuditSnapshots.CreateBoilStepAudit(
                result,
                command.Command.ExpectedSessionConcurrencyVersion,
                command.Command.ExpectedStepConcurrencyVersion,
                session.BrewPlanId,
                session.PlanRevisionId,
                previousCalculationId,
                consequenceCodes,
                verifiedConfirmation?.IssuedAtUtc,
                verifiedConfirmation?.ExpiresAtUtc,
                verifiedConfirmation?.PreviewHash
            ),
            CreatedAt = now,
        };

        session.BoilStepId = isSet ? targetStep.StepId : null;
        session.UpdatedAt = now;
        this.AdvanceSessionVersionOnce(session, nextSessionVersion);

        this.unitOfWork.Add(operation);
        this.unitOfWork.Add(brewEvent);
        this.unitOfWork.Add(audit);

        var commitError = await this.CommitMutationAsync(
            transaction,
            session,
            ownerId,
            nextSessionVersion,
            now,
            audit,
            cancellationToken
        );
        if (commitError is not null)
        {
            return CommandResult<BrewSessionBoilStepResult>.Failure(commitError);
        }

        return CommandResult<BrewSessionBoilStepResult>.Success(result);
    }

    private async Task<IUnitOfWorkTransaction> BeginCleanTransactionAsync(
        CancellationToken cancellationToken
    )
    {
        this.dbContext.ChangeTracker.DetectChanges();
        if (this.dbContext.ChangeTracker.HasChanges())
        {
            throw new InvalidOperationException(
                "Cannot start a boil step write operation when the scoped DbContext has pending unsaved changes."
            );
        }

        BrewSessionTransactionGuard.EnsureAutoDetectChangesEnabled(
            this.dbContext,
            "a boil step write operation"
        );

        return await this.unitOfWork.BeginTransactionAsync(cancellationToken);
    }

    private void DetachUnchangedSession(Guid ownerId, Guid brewSessionId)
    {
        var entries = this
            .dbContext.ChangeTracker.Entries<BrewSessionRow>()
            .Where(e =>
                e.State == EntityState.Unchanged
                && e.Entity.UserId == ownerId
                && e.Entity.Id == brewSessionId
            )
            .ToList();

        foreach (var entry in entries)
        {
            entry.State = EntityState.Detached;
        }
    }

    private async Task<(
        BrewSessionRow? Session,
        CommandError? Error
    )> LoadOwnedSessionForBoilStepChangeAsync(
        Guid ownerId,
        Guid brewSessionId,
        long expectedConcurrencyVersion,
        CancellationToken cancellationToken
    )
    {
        this.DetachUnchangedSession(ownerId, brewSessionId);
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

        if (
            session.ArchivedAt is not null
            || !BrewSessionBoilStepValidation.IsWritableSessionStatus(session.Status)
        )
        {
            return (null, new CommandError(CommandFailureKind.Conflict, "BrewSessionId"));
        }

        if (session.BrewPlanId == Guid.Empty || session.PlanRevisionId == Guid.Empty)
        {
            return (null, new CommandError(CommandFailureKind.InvalidData, "PlanRevisionId"));
        }

        if (session.ConcurrencyVersion < 1L)
        {
            return (null, new CommandError(CommandFailureKind.InvalidData, "BoilStepId"));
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

        if (
            session.CurrentCalculationId.HasValue
            && session.CurrentCalculationId.Value == Guid.Empty
        )
        {
            return (null, new CommandError(CommandFailureKind.InvalidData, "CurrentCalculationId"));
        }

        return (session, null);
    }

    private void AdvanceSessionVersionOnce(BrewSessionRow session, long nextVersion)
    {
        var entry = this.dbContext.Entry(session);
        if (entry.State != EntityState.Detached)
        {
            entry.Property(x => x.UpdatedAt).IsModified = true;
        }
        else
        {
            session.ConcurrencyVersion = nextVersion;
        }
    }

    private async Task<CommandError?> CommitMutationAsync(
        IUnitOfWorkTransaction transaction,
        BrewSessionRow session,
        Guid ownerId,
        long nextSessionVersion,
        DateTimeOffset now,
        DomainAuditRow audit,
        CancellationToken cancellationToken
    )
    {
        try
        {
            await this.unitOfWork.SaveChangesAsync(cancellationToken);

            var recalcResult = await this.actualResultAutoRecalculator.ApplyAfterDomainFlushAsync(
                session,
                new BrewActualResultWriteContext(
                    ownerId,
                    session.Id,
                    nextSessionVersion,
                    now,
                    OperationCreatedCorrectionIdsByRevisionId: null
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

    private static bool IsStepProjectionValid(
        OwnedBoilStepProjection step,
        Guid ownerId,
        Guid sessionId,
        Guid brewPlanId,
        Guid planRevisionId,
        bool requireTimedKind
    ) =>
        step.StepId != Guid.Empty
        && step.UserId == ownerId
        && step.BrewSessionId == sessionId
        && step.BrewPlanId == brewPlanId
        && step.PlanRevisionId == planRevisionId
        && step.ConcurrencyVersion >= 1L
        && !string.IsNullOrWhiteSpace(step.NameSnapshot)
        && BrewSessionBoilStepValidation.IsKnownStepKind(step.Kind)
        && (!requireTimedKind || string.Equals(step.Kind, "Timed", StringComparison.Ordinal))
        && BrewSessionBoilStepValidation.IsKnownStepStatus(step.Status)
        && !BrewSessionBoilStepValidation.HasSubMicrosecondPrecision(step.ActualStartAt)
        && !BrewSessionBoilStepValidation.HasSubMicrosecondPrecision(step.ActualEndAt)
        && (
            !step.ActualStartAt.HasValue
            || !step.ActualEndAt.HasValue
            || step.ActualEndAt.Value.ToUniversalTime()
                >= step.ActualStartAt.Value.ToUniversalTime()
        );

    private static BrewSessionBoilStepSnapshot BuildSnapshot(OwnedBoilStepProjection step) =>
        new(
            step.StepId,
            step.ConcurrencyVersion,
            step.Kind,
            step.NameSnapshot,
            step.Status,
            step.ActualStartAt?.ToUniversalTime(),
            step.ActualEndAt?.ToUniversalTime()
        );

    private static void ValidateOwner(Guid ownerId)
    {
        if (ownerId == Guid.Empty)
        {
            throw new ArgumentException("Owner id must not be empty.", nameof(ownerId));
        }
    }
}
