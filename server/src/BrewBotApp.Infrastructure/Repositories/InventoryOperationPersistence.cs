using System.Text.Json;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace BrewBotApp.Infrastructure.Repositories;

internal static class InventoryOperationPersistence
{
    internal const string OperationStatusCommitted = "Committed";
    internal const string AuditEntityKindInventoryItem = "InventoryItem";
    internal const string ReservationStatusActive = "Active";
    private const string idempotencyUniqueConstraint = "uq_domain_operation_idempotency";

    internal delegate bool AuditDocumentParser<T>(JsonDocument? document, out T? parsed);

    internal static Task<ExistingOperation?> LookupExistingOperationAsync(
        IUnitOfWork unitOfWork,
        Guid ownerId,
        string idempotencyKey,
        CancellationToken cancellationToken
    ) =>
        unitOfWork
            .GetTable<DomainOperationRow>()
            .AsNoTracking()
            .Where(op => op.UserId == ownerId && op.IdempotencyKey == idempotencyKey)
            .Select(op => new ExistingOperation(
                op.Id,
                op.Kind,
                op.RequestHash,
                op.Status,
                op.CommittedAt,
                op.TargetSessionId,
                op.TargetPlanId
            ))
            .SingleOrDefaultAsync(cancellationToken);

    internal static CommandError? ValidateReplayHeader(
        ExistingOperation existingOperation,
        string expectedKind,
        string expectedRequestHash,
        long expectedConcurrencyVersion
    )
    {
        if (
            !string.Equals(
                existingOperation.Status,
                OperationStatusCommitted,
                StringComparison.Ordinal
            )
            || !string.Equals(existingOperation.Kind, expectedKind, StringComparison.Ordinal)
            || !string.Equals(
                existingOperation.RequestHash,
                expectedRequestHash,
                StringComparison.Ordinal
            )
        )
        {
            return new CommandError(CommandFailureKind.Conflict, "IdempotencyKey");
        }

        if (existingOperation.CommittedAt is null || expectedConcurrencyVersion == long.MaxValue)
        {
            return new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey");
        }

        return null;
    }

    internal static async Task<(
        InventoryItemRow? Package,
        CommandError? Error
    )> LoadOwnedPackageForWriteAsync(
        IUnitOfWork unitOfWork,
        Guid ownerId,
        Guid packageId,
        long expectedConcurrencyVersion,
        CancellationToken cancellationToken
    )
    {
        var package = await unitOfWork
            .GetTable<InventoryItemRow>()
            .SingleOrDefaultAsync(
                item => item.UserId == ownerId && item.Id == packageId,
                cancellationToken
            );

        if (package is null)
        {
            return (null, new CommandError(CommandFailureKind.NotFound, "PackageId"));
        }

        if (package.ArchivedAt is not null)
        {
            return (null, new CommandError(CommandFailureKind.Conflict, "PackageId"));
        }

        if (
            package.ConcurrencyVersion == long.MaxValue
            || package.ConcurrencyVersion != expectedConcurrencyVersion
        )
        {
            return (
                null,
                new CommandError(CommandFailureKind.Conflict, "ExpectedConcurrencyVersion")
            );
        }

        return (package, null);
    }

    internal static Task<string?> ResolveCanonicalNameAsync(
        IUnitOfWork unitOfWork,
        Guid canonicalId,
        CancellationToken cancellationToken
    ) =>
        unitOfWork
            .GetTable<CanonicalIngredientRow>()
            .AsNoTracking()
            .Where(c => c.Id == canonicalId)
            .Select(c => c.Name)
            .SingleOrDefaultAsync(cancellationToken);

    internal static void MarkUpdatedAtModifiedIfAttached(
        BrewBotDbContext dbContext,
        InventoryItemRow package
    )
    {
        var entry = dbContext.Entry(package);
        if (entry.State != EntityState.Detached)
        {
            entry.Property(x => x.UpdatedAt).IsModified = true;
        }
    }

    internal static DomainOperationRow CreateOperationRow(
        Guid operationId,
        Guid ownerId,
        string kind,
        string idempotencyKey,
        string requestHash,
        DateTimeOffset committedAt
    ) =>
        new()
        {
            Id = operationId,
            UserId = ownerId,
            Kind = kind,
            IdempotencyKey = idempotencyKey,
            RequestHash = requestHash,
            Status = OperationStatusCommitted,
            CommittedAt = committedAt,
            CreatedAt = committedAt,
            UpdatedAt = committedAt,
            ConcurrencyVersion = 1L,
        };

    internal static DomainAuditRow CreateAuditRow(
        Guid auditId,
        Guid ownerId,
        Guid operationId,
        Guid entityId,
        string action,
        JsonDocument details,
        DateTimeOffset committedAt
    ) =>
        new()
        {
            Id = auditId,
            UserId = ownerId,
            OperationId = operationId,
            EntityKind = AuditEntityKindInventoryItem,
            EntityId = entityId,
            Action = action,
            Details = details,
            CreatedAt = committedAt,
        };

    internal static Task<(bool Ok, T? Parsed)> LoadAndParseSingleAuditAsync<T>(
        IUnitOfWork unitOfWork,
        Guid ownerId,
        Guid operationId,
        Guid packageId,
        string action,
        AuditDocumentParser<T> parser,
        CancellationToken cancellationToken
    ) =>
        LoadAndParseSingleAuditAsync(
            unitOfWork,
            ownerId,
            operationId,
            AuditEntityKindInventoryItem,
            packageId,
            action,
            parser,
            cancellationToken
        );

    internal static async Task<(bool Ok, T? Parsed)> LoadAndParseSingleAuditAsync<T>(
        IUnitOfWork unitOfWork,
        Guid ownerId,
        Guid operationId,
        string entityKind,
        Guid? entityId,
        string action,
        AuditDocumentParser<T> parser,
        CancellationToken cancellationToken
    )
    {
        var query = unitOfWork
            .GetTable<DomainAuditRow>()
            .AsNoTracking()
            .Where(a =>
                a.UserId == ownerId
                && a.OperationId == operationId
                && a.EntityKind == entityKind
                && a.Action == action
            );

        if (entityId.HasValue)
        {
            var id = entityId.Value;
            query = query.Where(a => a.EntityId == id);
        }

        var auditRows = await query.Select(a => a.Details).ToListAsync(cancellationToken);

        try
        {
            if (auditRows.Count != 1 || !parser(auditRows[0], out var parsed))
            {
                return (false, default);
            }

            return (true, parsed);
        }
        finally
        {
            foreach (var document in auditRows)
            {
                document?.Dispose();
            }
        }
    }

    internal static async Task<CommandError?> ExecuteCommitWithConflictMappingAsync(
        IUnitOfWorkTransaction transaction,
        CancellationToken cancellationToken
    )
    {
        try
        {
            await transaction.CommitAsync(cancellationToken);
            return null;
        }
        catch (DbUpdateConcurrencyException)
        {
            return new CommandError(CommandFailureKind.Conflict, "ExpectedConcurrencyVersion");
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
    }

    internal sealed record ExistingOperation(
        Guid Id,
        string Kind,
        string RequestHash,
        string Status,
        DateTimeOffset? CommittedAt,
        Guid? TargetSessionId = null,
        Guid? TargetPlanId = null
    );
}
