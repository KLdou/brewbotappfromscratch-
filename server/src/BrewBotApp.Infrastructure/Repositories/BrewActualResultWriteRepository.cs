using System.Globalization;
using System.Text.Json;
using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewMeasurements.Models.Commands;
using BrewBotApp.Application.BrewMeasurements.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed partial class BrewActualResultWriteRepository(
    IUnitOfWork unitOfWork,
    BrewBotDbContext dbContext,
    IBrewActualResultWriter actualResultWriter,
    TimeProvider? timeProvider = null
) : IBrewActualResultWriteRepository
{
    private const string operationKind = "BrewActualResultRecalculate";
    private const string eventKind = "ActualResultCalculated";
    private const string auditEntityKind = "BrewCalculation";
    private const string idempotencyUniqueConstraint = "uq_domain_operation_idempotency";

    private readonly IUnitOfWork unitOfWork =
        unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
    private readonly BrewBotDbContext dbContext =
        dbContext ?? throw new ArgumentNullException(nameof(dbContext));
    private readonly IBrewActualResultWriter actualResultWriter =
        actualResultWriter ?? throw new ArgumentNullException(nameof(actualResultWriter));
    private readonly TimeProvider timeProvider = timeProvider ?? TimeProvider.System;

    public async Task<CommandResult<BrewActualResultCommandResult>> RecalculateAsync(
        Guid ownerId,
        PreparedRecalculateBrewActualResult command,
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
                return CommandResult<BrewActualResultCommandResult>.Failure(
                    new CommandError(CommandFailureKind.Conflict, "IdempotencyKey")
                );
            }

            if (
                existingOp.CommittedAt is null
                || command.Command.ExpectedSessionConcurrencyVersion == long.MaxValue
                || existingOp.HasConfirmedPreviewHash
                || existingOp.HasConfirmedAt
                || existingOp.HasConfirmationSourceMessageId
                || existingOp.HasConfirmationCallbackDigest
            )
            {
                await transaction.RollbackCleanAsync(cancellationToken);
                return CommandResult<BrewActualResultCommandResult>.Failure(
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
                ? CommandResult<BrewActualResultCommandResult>.Failure(replayError)
                : CommandResult<BrewActualResultCommandResult>.Success(replayPayload!);
        }

        await BrewSessionWriteLocks.AcquireOwnerSessionLockAsync(
            this.dbContext,
            ownerId,
            cancellationToken
        );

        var (session, sessionError) = await this.LoadOwnedSessionForRecalculateAsync(
            ownerId,
            command.Command.BrewSessionId,
            command.Command.ExpectedSessionConcurrencyVersion,
            cancellationToken
        );
        if (sessionError is not null)
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return CommandResult<BrewActualResultCommandResult>.Failure(sessionError);
        }

        var now = BrewActualResultValidation.NormalizeUtcToMicroseconds(
            this.timeProvider.GetUtcNow()
        );
        var nextSessionVersion = checked(session!.ConcurrencyVersion + 1L);
        var previousCalculationId = session.CurrentCalculationId;

        JsonDocument? mainAuditDetails = null;
        try
        {
            // Phase 1: Advance session version once while keeping previous CurrentCalculationId intact
            // so IBrewActualResultWriter.StageAsync can read prior calculation preferences.
            session.UpdatedAt = now;
            this.AdvanceSessionVersionOnce(session, nextSessionVersion);
            await this.unitOfWork.SaveChangesAsync(cancellationToken);

            var stageResult = await this.actualResultWriter.StageAsync(
                new BrewActualResultWriteContext(
                    ownerId,
                    session.Id,
                    nextSessionVersion,
                    now,
                    OperationCreatedCorrectionIdsByRevisionId: null
                ),
                cancellationToken
            );
            if (!stageResult.IsSuccess || stageResult.Value is null)
            {
                await transaction.DisposeAsync();
                return CommandResult<BrewActualResultCommandResult>.Failure(
                    stageResult.Error
                        ?? new CommandError(CommandFailureKind.InvalidData, "Calculation")
                );
            }

            // Phase 2: Flush calculation graph, operation, event, and audit rows BEFORE setting
            // session.CurrentCalculationId to satisfy FK brew_session.current_calculation_id -> brew_calculation.id.
            var receipt = stageResult.Value;
            if (!TryNormalizePublicSnapshot(receipt, out var normalizedSnapshot))
            {
                await transaction.DisposeAsync();
                return CommandResult<BrewActualResultCommandResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidData, "Calculation")
                );
            }

            var operationId = Guid.NewGuid();

            var operation = InventoryOperationPersistence.CreateOperationRow(
                operationId,
                ownerId,
                operationKind,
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
                Kind = eventKind,
                OccurredAt = now,
                Description = string.Format(
                    CultureInfo.InvariantCulture,
                    "Calculated actual brew results ({0:D}).",
                    receipt.CalculationId
                ),
                CreatedAt = now,
            };

            var result = new BrewActualResultCommandResult(
                BrewSessionId: session.Id,
                SessionConcurrencyVersion: nextSessionVersion,
                OperationId: operationId,
                CommittedAt: now,
                WasReplayed: false,
                CalculationId: receipt.CalculationId,
                PreviousCalculationId: previousCalculationId,
                Snapshot: normalizedSnapshot!,
                CreatedCorrectionIds: receipt.CreatedCorrectionIds
            );

            mainAuditDetails = BrewActualResultAuditSnapshots.CreateRecalculateAudit(
                result,
                receipt,
                command.Command.ExpectedSessionConcurrencyVersion
            );

            var mainAudit = new DomainAuditRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                OperationId = operationId,
                EntityKind = auditEntityKind,
                EntityId = receipt.CalculationId,
                Action = operationKind,
                Details = mainAuditDetails,
                CreatedAt = now,
            };

            this.unitOfWork.Add(operation);
            this.unitOfWork.Add(brewEvent);
            this.unitOfWork.Add(mainAudit);

            foreach (var correctionId in receipt.CreatedCorrectionIds)
            {
                this.unitOfWork.Add(
                    new DomainAuditRow
                    {
                        Id = Guid.NewGuid(),
                        UserId = ownerId,
                        OperationId = operationId,
                        EntityKind = BrewMeasurementCorrectionAuditLinks.EntityKind,
                        EntityId = correctionId,
                        Action = BrewMeasurementCorrectionAuditLinks.CreatedAction,
                        Details = null,
                        CreatedAt = now,
                    }
                );
            }

            await this.unitOfWork.SaveChangesAsync(cancellationToken);

            // Phase 3: Atomically update CurrentCalculationId without a second ConcurrencyVersion advance.
            session.CurrentCalculationId = receipt.CalculationId;
            using (this.dbContext.SuppressConcurrencyVersionAdvance())
            {
                await this.unitOfWork.SaveChangesAsync(cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);
            return CommandResult<BrewActualResultCommandResult>.Success(result);
        }
        catch (DbUpdateConcurrencyException)
        {
            mainAuditDetails?.Dispose();
            return CommandResult<BrewActualResultCommandResult>.Failure(
                new CommandError(CommandFailureKind.Conflict, "ExpectedSessionConcurrencyVersion")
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
            mainAuditDetails?.Dispose();
            return CommandResult<BrewActualResultCommandResult>.Failure(
                new CommandError(CommandFailureKind.Conflict, "IdempotencyKey")
            );
        }
        catch
        {
            mainAuditDetails?.Dispose();
            throw;
        }
    }

    private async Task<IUnitOfWorkTransaction> BeginCleanTransactionAsync(
        CancellationToken cancellationToken
    )
    {
        this.dbContext.ChangeTracker.DetectChanges();
        if (this.dbContext.ChangeTracker.HasChanges())
        {
            throw new InvalidOperationException(
                "Cannot start an actual result recalculation when the scoped DbContext has pending unsaved changes."
            );
        }

        BrewSessionTransactionGuard.EnsureAutoDetectChangesEnabled(
            this.dbContext,
            "an actual result recalculation"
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
    )> LoadOwnedSessionForRecalculateAsync(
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
            || string.Equals(session.Status, "Cancelled", StringComparison.Ordinal)
        )
        {
            return (null, new CommandError(CommandFailureKind.Conflict, "BrewSessionId"));
        }

        if (!BrewActualResultValidation.IsWritableSessionStatus(session.Status))
        {
            return (null, new CommandError(CommandFailureKind.InvalidData, "Status"));
        }

        if (session.BrewPlanId == Guid.Empty || session.PlanRevisionId == Guid.Empty)
        {
            return (null, new CommandError(CommandFailureKind.InvalidData, "BrewPlanId"));
        }

        if (session.ConcurrencyVersion < 1L)
        {
            return (
                null,
                new CommandError(CommandFailureKind.InvalidData, "SessionConcurrencyVersion")
            );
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

    private static bool TryNormalizePublicSnapshot(
        BrewActualResultWriteReceipt receipt,
        out BrewActualResultSnapshot? normalizedSnapshot
    )
    {
        normalizedSnapshot = null;
        var snapshot = receipt.Snapshot;
        if (
            snapshot is null
            || snapshot.MeasurementInputs is null
            || snapshot.UsageInputs is null
            || receipt.MeasurementInputs is null
            || receipt.UsageInputs is null
            || snapshot.MeasurementInputs.Count != receipt.MeasurementInputs.Count
            || snapshot.UsageInputs.Count != receipt.UsageInputs.Count
        )
        {
            return false;
        }

        var receiptMeasurementsByKey = new Dictionary<
            (string Role, Guid RevisionId),
            BrewActualResultMeasurementInputReceipt
        >(receipt.MeasurementInputs.Count);
        foreach (var item in receipt.MeasurementInputs)
        {
            if (
                string.IsNullOrWhiteSpace(item.Role)
                || item.MeasurementId == Guid.Empty
                || item.MeasurementRevisionId == Guid.Empty
                || item.CorrectionId == Guid.Empty
                || !receiptMeasurementsByKey.TryAdd((item.Role, item.MeasurementRevisionId), item)
            )
            {
                return false;
            }
        }

        var normalizedMeasurements = new List<BrewActualResultMeasurementInput>(
            snapshot.MeasurementInputs.Count
        );
        var seenMeasurementKeys = new HashSet<(string Role, Guid RevisionId)>();
        foreach (var mi in snapshot.MeasurementInputs)
        {
            var key = (mi.Role, mi.MeasurementRevisionId);
            if (
                !seenMeasurementKeys.Add(key)
                || !receiptMeasurementsByKey.TryGetValue(key, out var receiptItem)
                || mi.MeasurementId != receiptItem.MeasurementId
                || (mi.CorrectionId.HasValue && mi.CorrectionId.Value != receiptItem.CorrectionId)
                || mi.CorrectionOutcome is null
            )
            {
                return false;
            }

            normalizedMeasurements.Add(mi with { CorrectionId = receiptItem.CorrectionId });
        }

        var receiptUsagesById = new Dictionary<Guid, Guid>(receipt.UsageInputs.Count);
        foreach (var item in receipt.UsageInputs)
        {
            if (
                item.UsageId == Guid.Empty
                || item.UsageRevisionId == Guid.Empty
                || !receiptUsagesById.TryAdd(item.UsageId, item.UsageRevisionId)
            )
            {
                return false;
            }
        }

        var seenUsageIds = new HashSet<Guid>();
        foreach (var ui in snapshot.UsageInputs)
        {
            if (
                !seenUsageIds.Add(ui.UsageId)
                || !receiptUsagesById.TryGetValue(ui.UsageId, out var expectedRevId)
                || ui.UsageRevisionId != expectedRevId
            )
            {
                return false;
            }
        }

        normalizedSnapshot = snapshot with
        {
            MeasurementInputs = normalizedMeasurements
                .OrderBy(i => i.Role, StringComparer.Ordinal)
                .ToArray(),
            UsageInputs = snapshot
                .UsageInputs.OrderBy(i => i.UsageId.ToString("D"), StringComparer.Ordinal)
                .ToArray(),
        };
        return true;
    }

    private static void ValidateOwner(Guid ownerId)
    {
        if (ownerId == Guid.Empty)
        {
            throw new ArgumentException("Owner id must not be empty.", nameof(ownerId));
        }
    }
}
