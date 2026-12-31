using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

internal sealed class AiQuotaReservationStore : IAiQuotaReservationStore
{
    private readonly IUnitOfWork unitOfWork;
    private readonly BrewBotDbContext dbContext;
    private readonly TimeProvider timeProvider;

    public AiQuotaReservationStore(
        IUnitOfWork unitOfWork,
        BrewBotDbContext dbContext,
        TimeProvider timeProvider
    )
    {
        this.unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
        this.dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        this.timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
    }

    public async Task<AiQuotaReservationResult> ReserveAsync(
        Guid ownerId,
        Guid attemptId,
        Guid correlationId,
        AiQuotaResource resource,
        int requestedUnits,
        int dailyLimit,
        CancellationToken cancellationToken = default
    )
    {
        AiQuotaReservationStore.ValidateReserveArguments(
            ownerId,
            attemptId,
            correlationId,
            resource,
            requestedUnits,
            dailyLimit
        );
        cancellationToken.ThrowIfCancellationRequested();
        this.EnsureCleanScope(attemptId, "reserve AI quota");

        var resourceName = AiQuotaReservationStore.ToStorageValue(resource);

        await using var transaction = await this.unitOfWork.BeginTransactionAsync(
            cancellationToken
        );
        TelegramInboxLockedRow.EnsureActiveTransaction(this.dbContext, "reserve AI quota");
        await this.EnsureReadCommittedAsync(cancellationToken);

        var ownerExists = await this.LockOwnerForUpdateAsync(ownerId, cancellationToken);
        if (!ownerExists)
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return AiQuotaReservationResult.OwnerNotFound();
        }

        // Separate fresh query after acquiring FOR UPDATE so READ COMMITTED observes committed rows.
        var existingAttempt = await this
            .dbContext.Database.SqlQuery<Guid>(
                $"""
                SELECT id AS "Value"
                FROM brew.ai_quota_reservation
                WHERE id = {attemptId}
                LIMIT 1
                """
            )
            .ToListAsync(cancellationToken);
        if (existingAttempt.Count != 0)
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return AiQuotaReservationResult.AttemptConflict();
        }

        var nowUtc = this.GetUtcTimestampOrThrow();
        var usageDay = DateOnly.FromDateTime(nowUtc.UtcDateTime);

        // Compute remaining allowance in arbitrary-precision numeric to avoid bigint overflow.
        var grantableRows = await this
            .dbContext.Database.SqlQuery<int>(
                $"""
                SELECT CAST(
                    GREATEST(
                        0::numeric,
                        LEAST(
                            CAST({requestedUnits} AS numeric),
                            CAST({dailyLimit} AS numeric) - COALESCE(
                                SUM(COALESCE(charged_units, reserved_units::bigint)::numeric),
                                0::numeric
                            )
                        )
                    ) AS integer
                ) AS "Value"
                FROM brew.ai_quota_reservation
                WHERE user_id = {ownerId}
                  AND usage_day = {usageDay}
                  AND resource = {resourceName}
                """
            )
            .ToListAsync(cancellationToken);
        if (grantableRows.Count != 1)
        {
            throw new InvalidOperationException(
                "Unexpected row count when computing daily AI quota allowance."
            );
        }

        var grantableUnits = grantableRows[0];
        if (
            grantableUnits <= 0
            || (resource == AiQuotaResource.AudioSeconds && grantableUnits < requestedUnits)
        )
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return AiQuotaReservationResult.DeniedExhausted(usageDay);
        }

        // Target only the primary key constraint (id) so non-PK DB errors always propagate.
        var affectedRows = await this.dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO brew.ai_quota_reservation (
                id,
                user_id,
                correlation_id,
                usage_day,
                resource,
                reserved_units,
                charged_units,
                created_at,
                updated_at,
                concurrency_version
            )
            VALUES (
                {attemptId},
                {ownerId},
                {correlationId},
                {usageDay},
                {resourceName},
                {grantableUnits},
                NULL,
                {nowUtc},
                {nowUtc},
                {1L}
            )
            ON CONFLICT (id) DO NOTHING
            """,
            cancellationToken
        );

        if (affectedRows == 0)
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return AiQuotaReservationResult.AttemptConflict();
        }

        if (affectedRows != 1)
        {
            throw new InvalidOperationException(
                "Unexpected affected row count from AI quota reservation insert."
            );
        }

        await transaction.CommitAsync(cancellationToken);
        return AiQuotaReservationResult.Granted(grantableUnits, usageDay);
    }

    public async Task<AiQuotaSettlementResult> SettleAsync(
        Guid ownerId,
        Guid attemptId,
        long chargedUnits,
        CancellationToken cancellationToken = default
    )
    {
        AiQuotaReservationStore.ValidateSettleArguments(ownerId, attemptId, chargedUnits);
        cancellationToken.ThrowIfCancellationRequested();
        this.EnsureCleanScope(attemptId, "settle AI quota");

        await using var transaction = await this.unitOfWork.BeginTransactionAsync(
            cancellationToken
        );
        TelegramInboxLockedRow.EnsureActiveTransaction(this.dbContext, "settle AI quota");
        await this.EnsureReadCommittedAsync(cancellationToken);

        var ownerExists = await this.LockOwnerForUpdateAsync(ownerId, cancellationToken);
        if (!ownerExists)
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return AiQuotaSettlementResult.NotFound();
        }

        // Separate fresh row lock scoped to ownerId; foreign/missing attempts look identical.
        var rows = await this
            .dbContext.Set<AiQuotaReservationRow>()
            .FromSqlInterpolated(
                $"""
                SELECT id, user_id, correlation_id, usage_day, resource, reserved_units, charged_units, created_at, updated_at, concurrency_version
                FROM brew.ai_quota_reservation
                WHERE id = {attemptId}
                  AND user_id = {ownerId}
                FOR UPDATE
                """
            )
            .AsTracking()
            .ToListAsync(cancellationToken);

        if (rows.Count == 0)
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return AiQuotaSettlementResult.NotFound();
        }

        if (rows.Count != 1)
        {
            throw new InvalidOperationException(
                "Unexpected row count when locking AI quota reservation for settlement."
            );
        }

        var row = rows[0];
        try
        {
            if (row.ChargedUnits.HasValue)
            {
                if (row.ChargedUnits.Value == chargedUnits)
                {
                    await transaction.RollbackCleanAsync(cancellationToken);
                    return AiQuotaSettlementResult.AlreadySettled(
                        row.ChargedUnits.Value,
                        row.UsageDay
                    );
                }

                await transaction.RollbackCleanAsync(cancellationToken);
                return AiQuotaSettlementResult.Conflict();
            }

            cancellationToken.ThrowIfCancellationRequested();

            var nowUtc = this.GetUtcTimestampOrThrow();
            row.ChargedUnits = chargedUnits;
            row.UpdatedAt = nowUtc < row.UpdatedAt ? row.UpdatedAt : nowUtc;
            this.dbContext.ChangeTracker.DetectChanges();
            // Keep UpdatedAt marked modified so BrewBotDbContext.AdvanceConcurrencyVersions cannot
            // overwrite a clamped timestamp with a backwards clock value.
            this.dbContext.Entry(row).Property(entity => entity.UpdatedAt).IsModified = true;

            await transaction.CommitAsync(cancellationToken);
            return AiQuotaSettlementResult.Settled(chargedUnits, row.UsageDay);
        }
        finally
        {
            this.DetachEntity(row);
        }
    }

    private async Task EnsureReadCommittedAsync(CancellationToken cancellationToken)
    {
        await this.dbContext.Database.ExecuteSqlRawAsync(
            "SET TRANSACTION ISOLATION LEVEL READ COMMITTED",
            cancellationToken
        );
    }

    private async Task<bool> LockOwnerForUpdateAsync(
        Guid ownerId,
        CancellationToken cancellationToken
    )
    {
        // Parameterized row lock without loading or mutating any tracked AppUserRow.
        var lockedOwners = await this
            .dbContext.Database.SqlQuery<Guid>(
                $"""
                SELECT id AS "Value"
                FROM brew.app_user
                WHERE id = {ownerId}
                FOR UPDATE
                """
            )
            .ToListAsync(cancellationToken);
        return lockedOwners.Count == 1;
    }

    private DateTimeOffset GetUtcTimestampOrThrow()
    {
        var rawNowUtc = this.timeProvider.GetUtcNow();
        if (rawNowUtc.Offset != TimeSpan.Zero)
        {
            throw new InvalidOperationException(
                "TimeProvider returned a non-UTC timestamp for AI quota accounting."
            );
        }

        return TelegramInboxLockedRow.TruncateToPostgresMicroseconds(rawNowUtc);
    }

    private void EnsureCleanScope(Guid attemptId, string operationDescription)
    {
        if (this.dbContext.Database.CurrentTransaction is not null)
        {
            throw new InvalidOperationException(
                $"Cannot {operationDescription} when a database transaction is already active on the scoped DbContext."
            );
        }

        this.dbContext.ChangeTracker.DetectChanges();
        if (this.dbContext.ChangeTracker.HasChanges())
        {
            throw new InvalidOperationException(
                $"Cannot {operationDescription} when the scoped DbContext has pending unsaved changes."
            );
        }

        if (this.dbContext.Set<AiQuotaReservationRow>().Local.Any(entity => entity.Id == attemptId))
        {
            throw new InvalidOperationException(
                $"Cannot {operationDescription} when the reservation row is already tracked in the scoped DbContext."
            );
        }
    }

    private void DetachEntity(AiQuotaReservationRow row)
    {
        var entry = this.dbContext.Entry(row);
        if (entry.State != EntityState.Detached)
        {
            entry.State = EntityState.Detached;
        }
    }

    private static string ToStorageValue(AiQuotaResource resource) =>
        resource switch
        {
            AiQuotaResource.Tokens => "Tokens",
            AiQuotaResource.AudioSeconds => "AudioSeconds",
            _ => throw new ArgumentOutOfRangeException(
                nameof(resource),
                "Unsupported AI quota resource."
            ),
        };

    private static void ValidateReserveArguments(
        Guid ownerId,
        Guid attemptId,
        Guid correlationId,
        AiQuotaResource resource,
        int requestedUnits,
        int dailyLimit
    )
    {
        if (ownerId == Guid.Empty)
        {
            throw new ArgumentException("OwnerId must be non-empty.", nameof(ownerId));
        }

        if (attemptId == Guid.Empty)
        {
            throw new ArgumentException("AttemptId must be non-empty.", nameof(attemptId));
        }

        if (correlationId == Guid.Empty)
        {
            throw new ArgumentException("CorrelationId must be non-empty.", nameof(correlationId));
        }

        if (!Enum.IsDefined(resource))
        {
            throw new ArgumentOutOfRangeException(
                nameof(resource),
                "Resource must be a defined AiQuotaResource value."
            );
        }

        if (requestedUnits <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(requestedUnits),
                "RequestedUnits must be positive."
            );
        }

        if (dailyLimit <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(dailyLimit),
                "DailyLimit must be positive."
            );
        }
    }

    private static void ValidateSettleArguments(Guid ownerId, Guid attemptId, long chargedUnits)
    {
        if (ownerId == Guid.Empty)
        {
            throw new ArgumentException("OwnerId must be non-empty.", nameof(ownerId));
        }

        if (attemptId == Guid.Empty)
        {
            throw new ArgumentException("AttemptId must be non-empty.", nameof(attemptId));
        }

        if (chargedUnits < 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(chargedUnits),
                "ChargedUnits must be nonnegative."
            );
        }
    }
}
