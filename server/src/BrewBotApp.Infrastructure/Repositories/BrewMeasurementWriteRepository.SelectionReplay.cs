using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewMeasurements.Models.Commands;
using BrewBotApp.Application.BrewMeasurements.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed partial class BrewMeasurementWriteRepository
{
    private async Task<(
        CommandResult<BrewMeasurementSelectionResult>? ReplayResult,
        CommandError? Error
    )> TryBeginSelectionIdempotentOperationAsync(
        Guid ownerId,
        PreparedChangeBrewMeasurementSelection command,
        IUnitOfWorkTransaction transaction,
        CancellationToken cancellationToken
    )
    {
        await InventoryWriteLocks.AcquireIdempotencyLockAsync(
            this.dbContext,
            ownerId,
            command.Command.IdempotencyKey,
            cancellationToken
        );

        var existing = await BuildExistingOperationQueryable(
                this.unitOfWork.GetTable<DomainOperationRow>(),
                ownerId,
                command.Command.IdempotencyKey
            )
            .SingleOrDefaultAsync(cancellationToken);

        if (existing is not null)
        {
            if (
                !string.Equals(
                    existing.Status,
                    InventoryOperationPersistence.OperationStatusCommitted,
                    StringComparison.Ordinal
                )
                || !string.Equals(
                    existing.Kind,
                    selectionChangeOperationKind,
                    StringComparison.Ordinal
                )
                || !string.Equals(
                    existing.RequestHash,
                    command.RequestHash,
                    StringComparison.Ordinal
                )
                || existing.TargetSessionId != command.Command.BrewSessionId
            )
            {
                await transaction.RollbackCleanAsync(cancellationToken);
                return (null, new CommandError(CommandFailureKind.Conflict, "IdempotencyKey"));
            }

            if (
                existing.CommittedAt is null
                || command.Command.ExpectedSessionConcurrencyVersion == long.MaxValue
            )
            {
                await transaction.RollbackCleanAsync(cancellationToken);
                return (null, new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey"));
            }

            var (payload, auditError) = await this.LoadAndParseSelectionAuditAsync(
                ownerId,
                existing.Id,
                existing.CommittedAt.Value,
                command.Command,
                cancellationToken
            );
            if (auditError is not null)
            {
                await transaction.RollbackCleanAsync(cancellationToken);
                return (null, auditError);
            }

            await transaction.RollbackCleanAsync(cancellationToken);
            return (CommandResult<BrewMeasurementSelectionResult>.Success(payload!), null);
        }

        await BrewSessionWriteLocks.AcquireOwnerSessionLockAsync(
            this.dbContext,
            ownerId,
            cancellationToken
        );
        return (null, null);
    }

    private async Task<(
        CommandResult<BrewMeasurementCorrectionResult>? ReplayResult,
        CommandError? Error
    )> TryBeginCorrectIdempotentOperationAsync(
        Guid ownerId,
        PreparedCorrectBrewMeasurement command,
        IUnitOfWorkTransaction transaction,
        CancellationToken cancellationToken
    )
    {
        await InventoryWriteLocks.AcquireIdempotencyLockAsync(
            this.dbContext,
            ownerId,
            command.Command.IdempotencyKey,
            cancellationToken
        );

        var existing = await BuildExistingOperationQueryable(
                this.unitOfWork.GetTable<DomainOperationRow>(),
                ownerId,
                command.Command.IdempotencyKey
            )
            .SingleOrDefaultAsync(cancellationToken);

        if (existing is not null)
        {
            if (
                !string.Equals(
                    existing.Status,
                    InventoryOperationPersistence.OperationStatusCommitted,
                    StringComparison.Ordinal
                )
                || !string.Equals(existing.Kind, correctOperationKind, StringComparison.Ordinal)
                || !string.Equals(
                    existing.RequestHash,
                    command.RequestHash,
                    StringComparison.Ordinal
                )
                || existing.TargetSessionId != command.Command.BrewSessionId
            )
            {
                await transaction.RollbackCleanAsync(cancellationToken);
                return (null, new CommandError(CommandFailureKind.Conflict, "IdempotencyKey"));
            }

            if (
                existing.CommittedAt is null
                || command.Command.ExpectedSessionConcurrencyVersion == long.MaxValue
            )
            {
                await transaction.RollbackCleanAsync(cancellationToken);
                return (null, new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey"));
            }

            var (payload, auditError) = await this.LoadAndParseCorrectionAuditAsync(
                ownerId,
                existing.Id,
                existing.CommittedAt.Value,
                command.Command,
                cancellationToken
            );
            if (auditError is not null)
            {
                await transaction.RollbackCleanAsync(cancellationToken);
                return (null, auditError);
            }

            await transaction.RollbackCleanAsync(cancellationToken);
            return (CommandResult<BrewMeasurementCorrectionResult>.Success(payload!), null);
        }

        await BrewSessionWriteLocks.AcquireOwnerSessionLockAsync(
            this.dbContext,
            ownerId,
            cancellationToken
        );
        return (null, null);
    }

    private async Task<(
        BrewMeasurementSelectionResult? Payload,
        CommandError? Error
    )> LoadAndParseSelectionAuditAsync(
        Guid ownerId,
        Guid operationId,
        DateTimeOffset committedAt,
        ChangeBrewMeasurementSelectionCommand command,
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
                && a.Action == selectionChangeOperationKind
            )
            .Select(a => new { a.EntityId, a.Details })
            .ToListAsync(cancellationToken);

        try
        {
            if (audits.Count != 1)
            {
                return (null, new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey"));
            }

            var row = audits[0];
            if (
                !BrewMeasurementSelectionAuditSnapshots.TryParseSelectionAudit(
                    row.Details,
                    operationId,
                    committedAt,
                    out var parsed
                )
                || parsed is null
                || row.EntityId != command.MeasurementId
                || parsed.Result.BrewSessionId != command.BrewSessionId
                || parsed.Result.MeasurementId != command.MeasurementId
                || parsed.Result.RevisionId != command.ExpectedCurrentRevisionId
                || !string.Equals(parsed.Result.Role, command.Role, StringComparison.Ordinal)
                || !string.Equals(parsed.Result.Action, command.Action, StringComparison.Ordinal)
                || parsed.Result.SessionConcurrencyVersion
                    != command.ExpectedSessionConcurrencyVersion + 1
                || parsed.WasConfirmed != (command.ConfirmedPreviewHash is not null)
                || !string.Equals(
                    parsed.ConfirmedPreviewHash,
                    command.ConfirmedPreviewHash,
                    StringComparison.Ordinal
                )
                || !DoesSelectionAuditMatchSemantics(parsed.Result, parsed.WasConfirmed, command)
            )
            {
                return (null, new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey"));
            }

            return (parsed.Result, null);
        }
        finally
        {
            foreach (var row in audits)
            {
                row.Details?.Dispose();
            }
        }
    }

    private static bool DoesSelectionAuditMatchSemantics(
        BrewMeasurementSelectionResult result,
        bool wasConfirmed,
        ChangeBrewMeasurementSelectionCommand command
    )
    {
        var isSet = string.Equals(command.Action, "Set", StringComparison.Ordinal);
        var isOg = string.Equals(command.Role, "OG", StringComparison.Ordinal);

        foreach (var snapshot in new[] { result.PreviousSelection, result.CurrentSelection })
        {
            if (
                snapshot is not null
                && !BrewMeasurementRoleRules.IsCompatible(
                    command.Role,
                    snapshot.Kind,
                    snapshot.Stage,
                    snapshot.FermentationContext
                )
            )
            {
                return false;
            }
        }

        if (isSet)
        {
            if (
                result.CurrentSelection is null
                || result.CurrentSelection.MeasurementId != command.MeasurementId
                || result.CurrentSelection.RevisionId != command.ExpectedCurrentRevisionId
            )
            {
                return false;
            }

            if (wasConfirmed)
            {
                if (
                    result.PreviousSelection is null
                    || result.PreviousSelection.MeasurementId == command.MeasurementId
                )
                {
                    return false;
                }
            }
            else if (result.PreviousSelection is not null)
            {
                return false;
            }

            var targetCorrCount = result.Corrections.Count(c =>
                c.MeasurementRevisionId == command.ExpectedCurrentRevisionId
            );
            if (targetCorrCount != 1)
            {
                return false;
            }

            if (!isOg)
            {
                return result.Corrections.Count == 1;
            }

            if (result.Corrections.Count is < 1 or > 2)
            {
                return false;
            }

            if (result.Corrections.Count == 2)
            {
                var dependent = result.Corrections.Single(c =>
                    c.MeasurementRevisionId != command.ExpectedCurrentRevisionId
                );
                if (
                    dependent.OriginalExtractRevisionId.HasValue
                    && dependent.OriginalExtractRevisionId.Value
                        != command.ExpectedCurrentRevisionId
                )
                {
                    return false;
                }
            }

            return true;
        }

        // Clear
        if (
            !wasConfirmed
            || result.CurrentSelection is not null
            || result.PreviousSelection is null
            || result.PreviousSelection.MeasurementId != command.MeasurementId
            || result.PreviousSelection.RevisionId != command.ExpectedCurrentRevisionId
        )
        {
            return false;
        }

        if (
            result.Corrections.Any(c =>
                c.MeasurementRevisionId == command.ExpectedCurrentRevisionId
            )
        )
        {
            return false;
        }

        if (!isOg)
        {
            return result.Corrections.Count == 0;
        }

        if (result.Corrections.Count > 1)
        {
            return false;
        }

        if (result.Corrections.Count == 1)
        {
            var dep = result.Corrections[0];
            if (dep.OriginalExtractRevisionId.HasValue || dep.OriginalExtractBrix.HasValue)
            {
                return false;
            }
        }

        return true;
    }

    private async Task<(
        BrewMeasurementCorrectionResult? Payload,
        CommandError? Error
    )> LoadAndParseCorrectionAuditAsync(
        Guid ownerId,
        Guid operationId,
        DateTimeOffset committedAt,
        CorrectBrewMeasurementCommand command,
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
                && a.Action == correctOperationKind
            )
            .Select(a => new { a.EntityId, a.Details })
            .ToListAsync(cancellationToken);

        try
        {
            if (audits.Count != 1)
            {
                return (null, new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey"));
            }

            var row = audits[0];
            if (
                !BrewMeasurementSelectionAuditSnapshots.TryParseCorrectionAudit(
                    row.Details,
                    operationId,
                    committedAt,
                    out var parsed
                )
                || parsed is null
                || row.EntityId != command.MeasurementId
                || parsed.BrewSessionId != command.BrewSessionId
                || parsed.MeasurementId != command.MeasurementId
                || parsed.RevisionId != command.ExpectedCurrentRevisionId
                || parsed.SessionConcurrencyVersion != command.ExpectedSessionConcurrencyVersion + 1
                || parsed.Corrections.Count != 1
                || parsed.Corrections[0].MeasurementRevisionId != command.ExpectedCurrentRevisionId
            )
            {
                return (null, new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey"));
            }

            return (parsed, null);
        }
        finally
        {
            foreach (var row in audits)
            {
                row.Details?.Dispose();
            }
        }
    }
}
