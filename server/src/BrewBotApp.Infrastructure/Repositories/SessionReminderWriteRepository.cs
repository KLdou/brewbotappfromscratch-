using System.Globalization;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Notifications;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed partial class SessionReminderWriteRepository(
    IUnitOfWork unitOfWork,
    BrewBotDbContext dbContext,
    TimeProvider? timeProvider = null
) : ISessionReminderWriteRepository
{
    private const string toggleOperationKind = "SessionRemindersToggle";
    private const string toggleEventKind = "SessionRemindersChanged";
    private const string stepOperationKind = "SessionReminderStepChange";
    private const string stepEventKind = "SessionReminderStepChanged";
    private const string auditEntityKind = "BrewSession";
    private const string idempotencyUniqueConstraint = "uq_domain_operation_idempotency";

    private readonly IUnitOfWork unitOfWork =
        unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
    private readonly BrewBotDbContext dbContext =
        dbContext ?? throw new ArgumentNullException(nameof(dbContext));
    private readonly TimeProvider timeProvider = timeProvider ?? TimeProvider.System;

    public async Task<CommandResult<SessionReminderSettingsResult>> SetSessionRemindersAsync(
        Guid ownerId,
        PreparedSetSessionReminders command,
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
                || !string.Equals(existingOp.Kind, toggleOperationKind, StringComparison.Ordinal)
                || !string.Equals(
                    existingOp.RequestHash,
                    command.RequestHash,
                    StringComparison.Ordinal
                )
                || existingOp.TargetSessionId != command.Command.BrewSessionId
            )
            {
                await transaction.RollbackCleanAsync(cancellationToken);
                return CommandResult<SessionReminderSettingsResult>.Failure(
                    new CommandError(CommandFailureKind.Conflict, "IdempotencyKey")
                );
            }

            if (
                existingOp.CommittedAt is null
                || command.Command.ExpectedSessionConcurrencyVersion == long.MaxValue
            )
            {
                await transaction.RollbackCleanAsync(cancellationToken);
                return CommandResult<SessionReminderSettingsResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey")
                );
            }

            var (replayPayload, replayError) = await this.LoadAndVerifyToggleReplayAsync(
                ownerId,
                existingOp.Id,
                existingOp.CommittedAt.Value,
                command,
                cancellationToken
            );
            await transaction.RollbackCleanAsync(cancellationToken);

            return replayError is not null
                ? CommandResult<SessionReminderSettingsResult>.Failure(replayError)
                : CommandResult<SessionReminderSettingsResult>.Success(replayPayload!);
        }

        await BrewSessionWriteLocks.AcquireOwnerSessionLockAsync(
            this.dbContext,
            ownerId,
            cancellationToken
        );

        var (session, sessionError) = await this.LoadOwnedWritableSessionAsync(
            ownerId,
            command.Command.BrewSessionId,
            command.Command.ExpectedSessionConcurrencyVersion,
            cancellationToken
        );
        if (sessionError is not null)
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return CommandResult<SessionReminderSettingsResult>.Failure(sessionError);
        }

        if (session!.RemindersEnabled == command.RemindersEnabled)
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return CommandResult<SessionReminderSettingsResult>.Failure(
                new CommandError(CommandFailureKind.Conflict, "RemindersEnabled")
            );
        }

        var now = SessionReminderValidation.NormalizeUtcToMicroseconds(
            this.timeProvider.GetUtcNow()
        );
        var operationId = Guid.NewGuid();
        var nextVersion = checked(session.ConcurrencyVersion + 1L);

        var before = CaptureSettingsSnapshot(session);
        var after = before with { RemindersEnabled = command.RemindersEnabled };

        var operation = InventoryOperationPersistence.CreateOperationRow(
            operationId,
            ownerId,
            toggleOperationKind,
            command.Command.IdempotencyKey,
            command.RequestHash,
            now
        );
        operation.TargetSessionId = session.Id;

        var brewEvent = new BrewEventRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            BrewSessionId = session.Id,
            OperationId = operationId,
            Kind = toggleEventKind,
            OccurredAt = now,
            Description = command.RemindersEnabled
                ? "Enabled session reminders."
                : "Disabled session reminders.",
            StepId = null,
            CreatedAt = now,
        };

        var result = new SessionReminderSettingsResult(
            session.Id,
            nextVersion,
            after.RemindersEnabled,
            after.BoilStepId,
            after.MashInStepId,
            after.MashOutStepId,
            after.GravityCheckStepId,
            WasReplayed: false,
            OperationId: operationId,
            CommittedAt: now
        );

        var audit = new DomainAuditRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            OperationId = operationId,
            EntityKind = auditEntityKind,
            EntityId = session.Id,
            Action = toggleOperationKind,
            Details = CreateToggleAudit(
                result,
                command.Command.ExpectedSessionConcurrencyVersion,
                before,
                after
            ),
            CreatedAt = now,
        };

        session.RemindersEnabled = command.RemindersEnabled;
        session.UpdatedAt = now;
        this.AdvanceSessionVersionOnce(session, nextVersion);

        this.unitOfWork.Add(operation);
        this.unitOfWork.Add(brewEvent);
        this.unitOfWork.Add(audit);

        var commitError = await this.CommitMutationAsync(transaction, audit, cancellationToken);
        if (commitError is not null)
        {
            return CommandResult<SessionReminderSettingsResult>.Failure(commitError);
        }

        return CommandResult<SessionReminderSettingsResult>.Success(result);
    }

    public async Task<CommandResult<SessionReminderSettingsResult>> ChangeReminderStepAsync(
        Guid ownerId,
        PreparedChangeSessionReminderStep command,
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
                || !string.Equals(existingOp.Kind, stepOperationKind, StringComparison.Ordinal)
                || !string.Equals(
                    existingOp.RequestHash,
                    command.RequestHash,
                    StringComparison.Ordinal
                )
                || existingOp.TargetSessionId != command.Command.BrewSessionId
            )
            {
                await transaction.RollbackCleanAsync(cancellationToken);
                return CommandResult<SessionReminderSettingsResult>.Failure(
                    new CommandError(CommandFailureKind.Conflict, "IdempotencyKey")
                );
            }

            if (
                existingOp.CommittedAt is null
                || command.Command.ExpectedSessionConcurrencyVersion == long.MaxValue
            )
            {
                await transaction.RollbackCleanAsync(cancellationToken);
                return CommandResult<SessionReminderSettingsResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey")
                );
            }

            var (replayPayload, replayError) = await this.LoadAndVerifyStepReplayAsync(
                ownerId,
                existingOp.Id,
                existingOp.CommittedAt.Value,
                command,
                cancellationToken
            );
            await transaction.RollbackCleanAsync(cancellationToken);

            return replayError is not null
                ? CommandResult<SessionReminderSettingsResult>.Failure(replayError)
                : CommandResult<SessionReminderSettingsResult>.Success(replayPayload!);
        }

        await BrewSessionWriteLocks.AcquireOwnerSessionLockAsync(
            this.dbContext,
            ownerId,
            cancellationToken
        );

        var (session, sessionError) = await this.LoadOwnedWritableSessionAsync(
            ownerId,
            command.Command.BrewSessionId,
            command.Command.ExpectedSessionConcurrencyVersion,
            cancellationToken
        );
        if (sessionError is not null)
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return CommandResult<SessionReminderSettingsResult>.Failure(sessionError);
        }

        var roleFieldName = GetRoleFieldName(command.Command.Role);
        var currentRoleStepId = GetRoleStepId(session!, command.Command.Role);
        var isSet = command.Command.Action == SessionReminderStepAction.Set;

        var targetStep = await BuildOwnedStepQueryable(
                this.unitOfWork.GetTable<BrewSessionStepRow>(),
                ownerId,
                session!.Id,
                command.Command.StepId
            )
            .SingleOrDefaultAsync(cancellationToken);

        if (targetStep is null)
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            if (
                !isSet
                && currentRoleStepId.HasValue
                && currentRoleStepId.Value == command.Command.StepId
            )
            {
                return CommandResult<SessionReminderSettingsResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidData, roleFieldName)
                );
            }

            return CommandResult<SessionReminderSettingsResult>.Failure(
                new CommandError(CommandFailureKind.NotFound, "StepId")
            );
        }

        if (
            !IsStepProjectionValid(
                targetStep,
                ownerId,
                session.Id,
                session.BrewPlanId,
                session.PlanRevisionId
            )
        )
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return CommandResult<SessionReminderSettingsResult>.Failure(
                new CommandError(CommandFailureKind.InvalidData, roleFieldName)
            );
        }

        if (targetStep.ConcurrencyVersion != command.Command.ExpectedStepConcurrencyVersion)
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return CommandResult<SessionReminderSettingsResult>.Failure(
                new CommandError(CommandFailureKind.Conflict, "ExpectedStepConcurrencyVersion")
            );
        }

        if (isSet)
        {
            if (
                !SessionReminderValidation.IsSelectableStepStatus(targetStep.Status)
                || currentRoleStepId == targetStep.StepId
            )
            {
                await transaction.RollbackCleanAsync(cancellationToken);
                return CommandResult<SessionReminderSettingsResult>.Failure(
                    new CommandError(CommandFailureKind.Conflict, "StepId")
                );
            }
        }
        else
        {
            if (!currentRoleStepId.HasValue || currentRoleStepId.Value != targetStep.StepId)
            {
                await transaction.RollbackCleanAsync(cancellationToken);
                return CommandResult<SessionReminderSettingsResult>.Failure(
                    new CommandError(CommandFailureKind.Conflict, "StepId")
                );
            }
        }

        var now = SessionReminderValidation.NormalizeUtcToMicroseconds(
            this.timeProvider.GetUtcNow()
        );
        var operationId = Guid.NewGuid();
        var nextVersion = checked(session.ConcurrencyVersion + 1L);
        Guid? nextRoleStepId = isSet ? targetStep.StepId : null;

        var before = CaptureSettingsSnapshot(session);
        var after = WithRoleStepId(before, command.Command.Role, nextRoleStepId);

        var operation = InventoryOperationPersistence.CreateOperationRow(
            operationId,
            ownerId,
            stepOperationKind,
            command.Command.IdempotencyKey,
            command.RequestHash,
            now
        );
        operation.TargetSessionId = session.Id;

        var brewEvent = new BrewEventRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            BrewSessionId = session.Id,
            OperationId = operationId,
            Kind = stepEventKind,
            OccurredAt = now,
            Description = string.Format(
                CultureInfo.InvariantCulture,
                "{0} {1} reminder step ({2}).",
                isSet ? "Set" : "Cleared",
                command.Command.Role,
                targetStep.NameSnapshot
            ),
            StepId = targetStep.StepId,
            CreatedAt = now,
        };

        var result = new SessionReminderSettingsResult(
            session.Id,
            nextVersion,
            after.RemindersEnabled,
            after.BoilStepId,
            after.MashInStepId,
            after.MashOutStepId,
            after.GravityCheckStepId,
            WasReplayed: false,
            OperationId: operationId,
            CommittedAt: now
        );

        var audit = new DomainAuditRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            OperationId = operationId,
            EntityKind = auditEntityKind,
            EntityId = session.Id,
            Action = stepOperationKind,
            Details = CreateStepChangeAudit(
                result,
                command.Command.ExpectedSessionConcurrencyVersion,
                command.Command.Role,
                command.Command.Action,
                command.Command.StepId,
                command.Command.ExpectedStepConcurrencyVersion,
                before,
                after
            ),
            CreatedAt = now,
        };

        SetRoleStepId(session, command.Command.Role, nextRoleStepId);
        session.UpdatedAt = now;
        this.AdvanceSessionVersionOnce(session, nextVersion);

        this.unitOfWork.Add(operation);
        this.unitOfWork.Add(brewEvent);
        this.unitOfWork.Add(audit);

        var commitError = await this.CommitMutationAsync(transaction, audit, cancellationToken);
        if (commitError is not null)
        {
            return CommandResult<SessionReminderSettingsResult>.Failure(commitError);
        }

        return CommandResult<SessionReminderSettingsResult>.Success(result);
    }

    private async Task<IUnitOfWorkTransaction> BeginCleanTransactionAsync(
        CancellationToken cancellationToken
    )
    {
        this.dbContext.ChangeTracker.DetectChanges();
        if (this.dbContext.ChangeTracker.HasChanges())
        {
            throw new InvalidOperationException(
                "Cannot start a session reminder write operation when the scoped DbContext has pending unsaved changes."
            );
        }

        BrewSessionTransactionGuard.EnsureAutoDetectChangesEnabled(
            this.dbContext,
            "a session reminder write operation"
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
    )> LoadOwnedWritableSessionAsync(
        Guid ownerId,
        Guid brewSessionId,
        long expectedConcurrencyVersion,
        CancellationToken cancellationToken
    )
    {
        this.DetachUnchangedSession(ownerId, brewSessionId);
        var session = await BuildTrackedSessionQueryable(
                this.unitOfWork.GetTable<BrewSessionRow>(),
                ownerId,
                brewSessionId
            )
            .SingleOrDefaultAsync(cancellationToken);

        if (session is null)
        {
            return (null, new CommandError(CommandFailureKind.NotFound, "BrewSessionId"));
        }

        if (
            session.ArchivedAt is not null
            || !SessionReminderValidation.IsWritableSessionStatus(session.Status)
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
            return (null, new CommandError(CommandFailureKind.InvalidData, "BrewSessionId"));
        }

        if (session.BoilStepId.HasValue && session.BoilStepId.Value == Guid.Empty)
        {
            return (null, new CommandError(CommandFailureKind.InvalidData, "BoilStepId"));
        }

        if (session.MashInStepId.HasValue && session.MashInStepId.Value == Guid.Empty)
        {
            return (null, new CommandError(CommandFailureKind.InvalidData, "MashInStepId"));
        }

        if (session.MashOutStepId.HasValue && session.MashOutStepId.Value == Guid.Empty)
        {
            return (null, new CommandError(CommandFailureKind.InvalidData, "MashOutStepId"));
        }

        if (session.GravityCheckStepId.HasValue && session.GravityCheckStepId.Value == Guid.Empty)
        {
            return (null, new CommandError(CommandFailureKind.InvalidData, "GravityCheckStepId"));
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
        DomainAuditRow audit,
        CancellationToken cancellationToken
    )
    {
        try
        {
            await this.unitOfWork.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return null;
        }
        catch (DbUpdateConcurrencyException exception)
            when (!EfUnitOfWork.HasCleanupFailure(exception))
        {
            audit.Details?.Dispose();
            return new CommandError(
                CommandFailureKind.Conflict,
                "ExpectedSessionConcurrencyVersion"
            );
        }
        catch (DbUpdateException exception)
            when (!EfUnitOfWork.HasCleanupFailure(exception)
                && exception.GetBaseException()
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
        OwnedReminderStepProjection step,
        Guid ownerId,
        Guid sessionId,
        Guid brewPlanId,
        Guid planRevisionId
    ) =>
        step.StepId != Guid.Empty
        && step.UserId == ownerId
        && step.BrewSessionId == sessionId
        && step.BrewPlanId == brewPlanId
        && step.PlanRevisionId == planRevisionId
        && step.ConcurrencyVersion >= 1L
        && !string.IsNullOrWhiteSpace(step.NameSnapshot)
        && SessionReminderValidation.IsKnownStepKind(step.Kind)
        && SessionReminderValidation.IsKnownStepStatus(step.Status);

    private static string GetRoleFieldName(SessionReminderStepRole role) =>
        role switch
        {
            SessionReminderStepRole.MashIn => "MashInStepId",
            SessionReminderStepRole.MashOut => "MashOutStepId",
            SessionReminderStepRole.GravityCheck => "GravityCheckStepId",
            _ => throw new ArgumentOutOfRangeException(nameof(role), role, null),
        };

    private static Guid? GetRoleStepId(BrewSessionRow session, SessionReminderStepRole role) =>
        role switch
        {
            SessionReminderStepRole.MashIn => session.MashInStepId,
            SessionReminderStepRole.MashOut => session.MashOutStepId,
            SessionReminderStepRole.GravityCheck => session.GravityCheckStepId,
            _ => throw new ArgumentOutOfRangeException(nameof(role), role, null),
        };

    private static void SetRoleStepId(
        BrewSessionRow session,
        SessionReminderStepRole role,
        Guid? stepId
    )
    {
        switch (role)
        {
            case SessionReminderStepRole.MashIn:
                session.MashInStepId = stepId;
                break;
            case SessionReminderStepRole.MashOut:
                session.MashOutStepId = stepId;
                break;
            case SessionReminderStepRole.GravityCheck:
                session.GravityCheckStepId = stepId;
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(role), role, null);
        }
    }

    private static ReminderSettingsSnapshot CaptureSettingsSnapshot(BrewSessionRow session) =>
        new(
            session.RemindersEnabled,
            session.BoilStepId,
            session.MashInStepId,
            session.MashOutStepId,
            session.GravityCheckStepId
        );

    private static ReminderSettingsSnapshot WithRoleStepId(
        ReminderSettingsSnapshot snapshot,
        SessionReminderStepRole role,
        Guid? stepId
    ) =>
        role switch
        {
            SessionReminderStepRole.MashIn => snapshot with { MashInStepId = stepId },
            SessionReminderStepRole.MashOut => snapshot with { MashOutStepId = stepId },
            SessionReminderStepRole.GravityCheck => snapshot with { GravityCheckStepId = stepId },
            _ => throw new ArgumentOutOfRangeException(nameof(role), role, null),
        };

    private static void ValidateOwner(Guid ownerId)
    {
        if (ownerId == Guid.Empty)
        {
            throw new ArgumentException("Owner id must not be empty.", nameof(ownerId));
        }
    }
}
