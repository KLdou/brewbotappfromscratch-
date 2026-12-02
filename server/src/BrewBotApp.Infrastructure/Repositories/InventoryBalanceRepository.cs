using System.Text.Json;
using System.Text.Json.Serialization;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Inventory;
using BrewBotApp.Application.Inventory.Balances;
using BrewBotApp.Application.Inventory.Models.Commands;
using BrewBotApp.Application.Inventory.Models.Results;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed class InventoryBalanceRepository : IInventoryBalanceRepository
{
    private const string operationKind = "CorrectInventoryPackageBalance";
    private const string operationStatusCommitted = "Committed";
    private const string adjustmentTransactionKind = "ManualAdjustment";
    private const string reservationStatusActive = "Active";
    private const string auditEntityKind = "InventoryItem";
    private const string auditActionCorrected = "InventoryPackageBalanceCorrected";
    private const string idempotencyUniqueConstraint = "uq_domain_operation_idempotency";
    private const int auditPayloadSchemaVersion = 1;
    private const decimal maxNumeric18Scale6 = 999999999999.999999m;

    private readonly IUnitOfWork unitOfWork;
    private readonly BrewBotDbContext dbContext;
    private readonly TimeProvider timeProvider;

    public InventoryBalanceRepository(
        IUnitOfWork unitOfWork,
        BrewBotDbContext dbContext,
        TimeProvider timeProvider
    )
    {
        this.unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
        this.dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        this.timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
    }

    public async Task<
        CommandResult<CorrectInventoryPackageBalanceResult>
    > CorrectPackageBalanceAsync(
        Guid ownerId,
        PreparedInventoryBalanceCorrection correction,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(correction);
        cancellationToken.ThrowIfCancellationRequested();

        await using var transaction = await this.unitOfWork.BeginTransactionAsync(
            cancellationToken
        );

        await InventoryWriteLocks.AcquireIdempotencyLockAsync(
            this.dbContext,
            ownerId,
            correction.IdempotencyKey,
            cancellationToken
        );

        var existingOperation = await this
            .unitOfWork.GetTable<DomainOperationRow>()
            .AsNoTracking()
            .Where(op => op.UserId == ownerId && op.IdempotencyKey == correction.IdempotencyKey)
            .Select(op => new
            {
                op.Id,
                op.Kind,
                op.RequestHash,
                op.Status,
                op.CommittedAt,
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (existingOperation is not null)
        {
            return await ReplayExistingOperationAsync(
                ownerId,
                correction,
                existingOperation.Id,
                existingOperation.Kind,
                existingOperation.RequestHash,
                existingOperation.Status,
                existingOperation.CommittedAt,
                cancellationToken
            );
        }

        await InventoryWriteLocks.AcquireOwnerStockLockAsync(
            this.dbContext,
            ownerId,
            cancellationToken
        );

        var package = await this
            .unitOfWork.GetTable<InventoryItemRow>()
            .SingleOrDefaultAsync(
                item => item.UserId == ownerId && item.Id == correction.PackageId,
                cancellationToken
            );

        if (package is null)
        {
            return Failure(
                CommandFailureKind.NotFound,
                nameof(PreparedInventoryBalanceCorrection.PackageId)
            );
        }

        if (package.ArchivedAt is not null)
        {
            return Failure(
                CommandFailureKind.Conflict,
                nameof(PreparedInventoryBalanceCorrection.PackageId)
            );
        }

        if (!string.Equals(package.InitialUnit, correction.Unit, StringComparison.Ordinal))
        {
            return Failure(
                CommandFailureKind.InvalidRequest,
                nameof(PreparedInventoryBalanceCorrection.Unit)
            );
        }

        if (
            package.ConcurrencyVersion == long.MaxValue
            || package.ConcurrencyVersion != correction.ExpectedConcurrencyVersion
        )
        {
            return Failure(
                CommandFailureKind.Conflict,
                nameof(PreparedInventoryBalanceCorrection.ExpectedConcurrencyVersion)
            );
        }

        if (package.CurrentAmount == correction.RemainingAmount)
        {
            return Failure(
                CommandFailureKind.InvalidRequest,
                nameof(PreparedInventoryBalanceCorrection.RemainingAmount)
            );
        }

        var previousAmount = package.CurrentAmount;
        var correctedAmount = correction.RemainingAmount;
        var deltaAmount = correctedAmount - previousAmount;
        var resultingConcurrencyVersion = package.ConcurrencyVersion + 1L;

        var shortfalls = await ComputeShortfallsAsync(
            ownerId,
            package,
            previousAmount,
            correctedAmount,
            cancellationToken
        );

        var utcNow = this.timeProvider.GetUtcNow().ToUniversalTime();
        var truncatedTicks = utcNow.UtcTicks - (utcNow.UtcTicks % 10L);
        var committedAt = new DateTimeOffset(truncatedTicks, TimeSpan.Zero);

        var operationId = Guid.NewGuid();
        var transactionId = Guid.NewGuid();
        var auditId = Guid.NewGuid();

        package.CurrentAmount = correctedAmount;

        this.unitOfWork.Add(
            new DomainOperationRow
            {
                Id = operationId,
                UserId = ownerId,
                Kind = operationKind,
                IdempotencyKey = correction.IdempotencyKey,
                RequestHash = correction.RequestHash,
                Status = operationStatusCommitted,
                CommittedAt = committedAt,
                CreatedAt = committedAt,
                UpdatedAt = committedAt,
                ConcurrencyVersion = 1L,
            }
        );

        this.unitOfWork.Add(
            new InventoryTransactionRow
            {
                Id = transactionId,
                UserId = ownerId,
                InventoryItemId = package.Id,
                OperationId = operationId,
                LineNumber = 0,
                Kind = adjustmentTransactionKind,
                AmountDelta = deltaAmount,
                CorrectionOfId = null,
                OccurredAt = correction.OccurredAt,
                Reason = correction.Reason,
                CreatedAt = committedAt,
            }
        );

        using var auditDetails = SerializeAlertSnapshot(shortfalls);
        this.unitOfWork.Add(
            new DomainAuditRow
            {
                Id = auditId,
                UserId = ownerId,
                OperationId = operationId,
                EntityKind = auditEntityKind,
                EntityId = package.Id,
                Action = auditActionCorrected,
                Details = auditDetails,
                CreatedAt = committedAt,
            }
        );

        try
        {
            await this.unitOfWork.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Failure(
                CommandFailureKind.Conflict,
                nameof(PreparedInventoryBalanceCorrection.ExpectedConcurrencyVersion)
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
            return Failure(
                CommandFailureKind.Conflict,
                nameof(PreparedInventoryBalanceCorrection.IdempotencyKey)
            );
        }

        return CommandResult<CorrectInventoryPackageBalanceResult>.Success(
            new CorrectInventoryPackageBalanceResult(
                operationId,
                package.Id,
                transactionId,
                previousAmount,
                correctedAmount,
                deltaAmount,
                package.InitialUnit,
                resultingConcurrencyVersion,
                committedAt,
                false,
                shortfalls
            )
        );
    }

    private async Task<
        CommandResult<CorrectInventoryPackageBalanceResult>
    > ReplayExistingOperationAsync(
        Guid ownerId,
        PreparedInventoryBalanceCorrection correction,
        Guid operationId,
        string kind,
        string requestHash,
        string status,
        DateTimeOffset? committedAt,
        CancellationToken cancellationToken
    )
    {
        if (
            !string.Equals(status, operationStatusCommitted, StringComparison.Ordinal)
            || !string.Equals(kind, operationKind, StringComparison.Ordinal)
            || !string.Equals(requestHash, correction.RequestHash, StringComparison.Ordinal)
        )
        {
            return Failure(
                CommandFailureKind.Conflict,
                nameof(PreparedInventoryBalanceCorrection.IdempotencyKey)
            );
        }

        if (committedAt is null || correction.ExpectedConcurrencyVersion == long.MaxValue)
        {
            return Failure(
                CommandFailureKind.InvalidData,
                nameof(PreparedInventoryBalanceCorrection.IdempotencyKey)
            );
        }

        var replayedRows = await (
            from tx in this.unitOfWork.GetTable<InventoryTransactionRow>().AsNoTracking()
            join item in this.unitOfWork.GetTable<InventoryItemRow>().AsNoTracking()
                on new { tx.UserId, Id = tx.InventoryItemId } equals new { item.UserId, item.Id }
            where
                tx.UserId == ownerId
                && tx.OperationId == operationId
                && tx.LineNumber == 0
                && tx.Kind == adjustmentTransactionKind
                && tx.InventoryItemId == correction.PackageId
            select new
            {
                tx.Id,
                tx.AmountDelta,
                item.InitialUnit,
            }
        ).ToListAsync(cancellationToken);

        if (replayedRows.Count != 1)
        {
            return Failure(
                CommandFailureKind.InvalidData,
                nameof(PreparedInventoryBalanceCorrection.IdempotencyKey)
            );
        }

        var replayed = replayedRows[0];
        decimal previousAmount;
        try
        {
            previousAmount = checked(correction.RemainingAmount - replayed.AmountDelta);
        }
        catch (OverflowException)
        {
            return Failure(
                CommandFailureKind.InvalidData,
                nameof(PreparedInventoryBalanceCorrection.IdempotencyKey)
            );
        }

        if (
            replayed.AmountDelta == 0m
            || decimal.Round(replayed.AmountDelta, 6) != replayed.AmountDelta
            || !string.Equals(replayed.InitialUnit, correction.Unit, StringComparison.Ordinal)
            || (
                string.Equals(replayed.InitialUnit, "each", StringComparison.Ordinal)
                && decimal.Truncate(replayed.AmountDelta) != replayed.AmountDelta
            )
            || previousAmount < 0m
            || previousAmount > maxNumeric18Scale6
        )
        {
            return Failure(
                CommandFailureKind.InvalidData,
                nameof(PreparedInventoryBalanceCorrection.IdempotencyKey)
            );
        }

        var auditRows = await this
            .unitOfWork.GetTable<DomainAuditRow>()
            .AsNoTracking()
            .Where(a =>
                a.UserId == ownerId
                && a.OperationId == operationId
                && a.EntityKind == auditEntityKind
                && a.EntityId == correction.PackageId
                && a.Action == auditActionCorrected
            )
            .Select(a => a.Details)
            .ToListAsync(cancellationToken);

        IReadOnlyList<InventoryBalanceShortfall> shortfalls;
        try
        {
            if (auditRows.Count != 1 || !TryParseAlertSnapshot(auditRows[0], out shortfalls))
            {
                return Failure(
                    CommandFailureKind.InvalidData,
                    nameof(PreparedInventoryBalanceCorrection.IdempotencyKey)
                );
            }
        }
        finally
        {
            foreach (var document in auditRows)
            {
                document?.Dispose();
            }
        }

        return CommandResult<CorrectInventoryPackageBalanceResult>.Success(
            new CorrectInventoryPackageBalanceResult(
                operationId,
                correction.PackageId,
                replayed.Id,
                previousAmount,
                correction.RemainingAmount,
                replayed.AmountDelta,
                replayed.InitialUnit,
                correction.ExpectedConcurrencyVersion + 1L,
                committedAt.Value,
                true,
                shortfalls
            )
        );
    }

    private async Task<IReadOnlyList<InventoryBalanceShortfall>> ComputeShortfallsAsync(
        Guid ownerId,
        InventoryItemRow package,
        decimal previousAmount,
        decimal correctedAmount,
        CancellationToken cancellationToken
    )
    {
        IReadOnlyList<InventoryReservationShortfallCalculator.PoolPackageBalance> poolPackages;
        IReadOnlyList<InventoryReservationShortfallCalculator.ActiveReservationSnapshot> reservations;

        if (package.CanonicalIngredientId is Guid canonicalId)
        {
            poolPackages = await this
                .unitOfWork.GetTable<InventoryItemRow>()
                .AsNoTracking()
                .Where(item =>
                    item.UserId == ownerId
                    && item.ArchivedAt == null
                    && item.CanonicalIngredientId == canonicalId
                    && item.InitialUnit == package.InitialUnit
                )
                .Select(item => new InventoryReservationShortfallCalculator.PoolPackageBalance(
                    item.Id,
                    item.CurrentAmount
                ))
                .ToListAsync(cancellationToken);

            var poolPackageIds = poolPackages.Select(p => p.PackageId).ToArray();
            reservations = await this
                .unitOfWork.GetTable<InventoryReservationRow>()
                .AsNoTracking()
                .Where(r =>
                    r.UserId == ownerId
                    && r.Status == reservationStatusActive
                    && r.RequiredUnit == package.InitialUnit
                    && r.ReservedAmount > 0m
                    && (
                        (
                            r.InventoryItemId != null
                            && poolPackageIds.Contains(r.InventoryItemId.Value)
                        ) || (r.InventoryItemId == null && r.CanonicalIngredientId == canonicalId)
                    )
                )
                .Select(r => new InventoryReservationShortfallCalculator.ActiveReservationSnapshot(
                    r.BrewPlanId,
                    r.InventoryItemId,
                    r.CanonicalIngredientId,
                    r.ReservedAmount,
                    r.RequiredUnit
                ))
                .ToListAsync(cancellationToken);
        }
        else
        {
            poolPackages =
            [
                new InventoryReservationShortfallCalculator.PoolPackageBalance(
                    package.Id,
                    previousAmount
                ),
            ];
            reservations = await this
                .unitOfWork.GetTable<InventoryReservationRow>()
                .AsNoTracking()
                .Where(r =>
                    r.UserId == ownerId
                    && r.Status == reservationStatusActive
                    && r.RequiredUnit == package.InitialUnit
                    && r.ReservedAmount > 0m
                    && r.InventoryItemId == package.Id
                )
                .Select(r => new InventoryReservationShortfallCalculator.ActiveReservationSnapshot(
                    r.BrewPlanId,
                    r.InventoryItemId,
                    r.CanonicalIngredientId,
                    r.ReservedAmount,
                    r.RequiredUnit
                ))
                .ToListAsync(cancellationToken);
        }

        return InventoryReservationShortfallCalculator.Calculate(
            package.Id,
            package.CanonicalIngredientId,
            package.InitialUnit,
            previousAmount,
            correctedAmount,
            poolPackages,
            reservations
        );
    }

    private static JsonDocument SerializeAlertSnapshot(
        IReadOnlyList<InventoryBalanceShortfall> shortfalls
    )
    {
        var payload = new AuditAlertPayload(
            auditPayloadSchemaVersion,
            shortfalls
                .Select(s => new AuditShortfallPayload(
                    s.Scope.ToString(),
                    s.MissingAmount,
                    [.. s.BrewPlanIds]
                ))
                .ToArray()
        );

        return JsonSerializer.SerializeToDocument(payload);
    }

    private static bool TryParseAlertSnapshot(
        JsonDocument? document,
        out IReadOnlyList<InventoryBalanceShortfall> shortfalls
    )
    {
        shortfalls = [];
        if (document is null)
        {
            return false;
        }

        var root = document.RootElement;
        if (
            root.ValueKind != JsonValueKind.Object
            || !root.TryGetProperty("schemaVersion", out var versionElement)
            || versionElement.ValueKind != JsonValueKind.Number
            || !versionElement.TryGetInt32(out var schemaVersion)
            || schemaVersion != auditPayloadSchemaVersion
            || !root.TryGetProperty("shortfalls", out var shortfallsElement)
            || shortfallsElement.ValueKind != JsonValueKind.Array
            || shortfallsElement.GetArrayLength() > 2
        )
        {
            return false;
        }

        var parsed = new List<InventoryBalanceShortfall>();
        var seenPackage = false;
        var seenCanonicalPool = false;

        foreach (var item in shortfallsElement.EnumerateArray())
        {
            if (
                item.ValueKind != JsonValueKind.Object
                || !item.TryGetProperty("scope", out var scopeElement)
                || scopeElement.ValueKind != JsonValueKind.String
            )
            {
                return false;
            }

            InventoryBalanceShortfallScope scope;
            var scopeText = scopeElement.GetString();
            if (
                string.Equals(
                    scopeText,
                    nameof(InventoryBalanceShortfallScope.Package),
                    StringComparison.Ordinal
                )
            )
            {
                if (seenPackage || seenCanonicalPool)
                {
                    return false;
                }

                seenPackage = true;
                scope = InventoryBalanceShortfallScope.Package;
            }
            else if (
                string.Equals(
                    scopeText,
                    nameof(InventoryBalanceShortfallScope.CanonicalPool),
                    StringComparison.Ordinal
                )
            )
            {
                if (seenCanonicalPool)
                {
                    return false;
                }

                seenCanonicalPool = true;
                scope = InventoryBalanceShortfallScope.CanonicalPool;
            }
            else
            {
                return false;
            }

            if (
                !item.TryGetProperty("missingAmount", out var missingElement)
                || missingElement.ValueKind != JsonValueKind.Number
                || !missingElement.TryGetDecimal(out var missingAmount)
                || missingAmount <= 0m
                || !item.TryGetProperty("brewPlanIds", out var plansElement)
                || plansElement.ValueKind != JsonValueKind.Array
                || plansElement.GetArrayLength() == 0
            )
            {
                return false;
            }

            var planIds = new List<Guid>(plansElement.GetArrayLength());
            var seenPlans = new HashSet<Guid>();
            foreach (var planElement in plansElement.EnumerateArray())
            {
                if (
                    planElement.ValueKind != JsonValueKind.String
                    || !Guid.TryParse(planElement.GetString(), out var planId)
                    || planId == Guid.Empty
                    || !seenPlans.Add(planId)
                )
                {
                    return false;
                }

                planIds.Add(planId);
            }

            planIds.Sort();
            parsed.Add(new InventoryBalanceShortfall(scope, missingAmount, planIds));
        }

        shortfalls = parsed;
        return true;
    }

    private static CommandResult<CorrectInventoryPackageBalanceResult> Failure(
        CommandFailureKind kind,
        string field
    ) => CommandResult<CorrectInventoryPackageBalanceResult>.Failure(new CommandError(kind, field));

    private sealed record AuditAlertPayload(
        [property: JsonPropertyName("schemaVersion")] int SchemaVersion,
        [property: JsonPropertyName("shortfalls")] IReadOnlyList<AuditShortfallPayload> Shortfalls
    );

    private sealed record AuditShortfallPayload(
        [property: JsonPropertyName("scope")] string Scope,
        [property: JsonPropertyName("missingAmount")] decimal MissingAmount,
        [property: JsonPropertyName("brewPlanIds")] IReadOnlyList<Guid> BrewPlanIds
    );
}
