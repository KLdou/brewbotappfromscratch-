using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

internal sealed class TelegramInboxClaimRepository : ITelegramInboxClaimRepository
{
    private const long postgresMicrosecondTicks = 10L;

    private readonly IUnitOfWork unitOfWork;
    private readonly BrewBotDbContext dbContext;
    private readonly TimeProvider timeProvider;

    public TelegramInboxClaimRepository(
        IUnitOfWork unitOfWork,
        BrewBotDbContext dbContext,
        TimeProvider timeProvider
    )
    {
        this.unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
        this.dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        this.timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
    }

    public async Task<TelegramInboxLeaseFence?> TryClaimAsync(
        string botKey,
        Guid inboxId,
        TimeSpan leaseDuration,
        CancellationToken cancellationToken = default
    )
    {
        TelegramInboxClaimRepository.ValidateArguments(botKey, inboxId, leaseDuration);
        cancellationToken.ThrowIfCancellationRequested();

        if (this.dbContext.Database.CurrentTransaction is not null)
        {
            throw new InvalidOperationException(
                "Cannot claim a Telegram inbox update when a database transaction is already active on the scoped DbContext."
            );
        }

        this.dbContext.ChangeTracker.DetectChanges();
        if (this.dbContext.ChangeTracker.HasChanges())
        {
            throw new InvalidOperationException(
                "Cannot claim a Telegram inbox update when the scoped DbContext has pending unsaved changes."
            );
        }

        if (
            this
                .dbContext.ChangeTracker.Entries<TelegramInboxRow>()
                .Any(entry => entry.Entity.Id == inboxId)
        )
        {
            throw new InvalidOperationException(
                "Cannot claim a Telegram inbox update when the target row is already tracked by the scoped DbContext."
            );
        }

        await using var transaction = await this.unitOfWork.BeginTransactionAsync(
            cancellationToken
        );
        if (this.dbContext.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException(
                "Cannot claim a Telegram inbox update without an active database transaction on the issuing DbContext."
            );
        }

        var rows = await this
            .dbContext.Set<TelegramInboxRow>()
            .FromSqlInterpolated(
                $"""
                SELECT
                    id,
                    bot_key,
                    update_id,
                    telegram_user_id,
                    verified_user_id,
                    chat_id,
                    status,
                    raw_update,
                    lease_until,
                    lease_owner,
                    attempts,
                    error_code,
                    created_at,
                    updated_at,
                    concurrency_version
                FROM brew.telegram_inbox
                WHERE id = {inboxId} AND bot_key = {botKey}
                FOR UPDATE
                """
            )
            .AsTracking()
            .ToListAsync(cancellationToken);

        if (rows.Count == 0)
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return null;
        }

        if (rows.Count > 1)
        {
            throw new InvalidOperationException(
                "Unexpected multiple Telegram inbox rows matched the target identifier."
            );
        }

        var row = rows[0];
        var nowUtc = TelegramInboxClaimRepository.TruncateToPostgresMicroseconds(
            this.timeProvider.GetUtcNow()
        );
        var leaseUntilUtc = TelegramInboxClaimRepository.ComputeCheckedLeaseUntilUtc(
            nowUtc,
            leaseDuration
        );
        var leaseToken = Guid.NewGuid();

        if (
            !TelegramInboxLeaseTransitions.TryClaim(
                row,
                leaseToken,
                nowUtc,
                leaseUntilUtc,
                out var fence
            )
        )
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            this.dbContext.Entry(row).State = EntityState.Detached;
            return null;
        }

        this.dbContext.ChangeTracker.DetectChanges();
        if (
            !await transaction.TryCommitBeforeAsync(
                fence.LeaseUntil,
                this.timeProvider,
                cancellationToken
            )
        )
        {
            this.dbContext.Entry(row).State = EntityState.Detached;
            return null;
        }

        return fence;
    }

    private static void ValidateArguments(string botKey, Guid inboxId, TimeSpan leaseDuration)
    {
        if (
            string.IsNullOrWhiteSpace(botKey)
            || !string.Equals(botKey, botKey.Trim(), StringComparison.Ordinal)
            || botKey.Contains('\0', StringComparison.Ordinal)
        )
        {
            throw new ArgumentException(
                "BotKey must be non-blank, have no leading or trailing whitespace, and contain no embedded NUL characters.",
                nameof(botKey)
            );
        }

        if (inboxId == Guid.Empty)
        {
            throw new ArgumentException("InboxId must not be empty.", nameof(inboxId));
        }

        if (leaseDuration.Ticks < TelegramInboxClaimRepository.postgresMicrosecondTicks)
        {
            throw new ArgumentOutOfRangeException(
                nameof(leaseDuration),
                "LeaseDuration must be positive and at least one microsecond."
            );
        }
    }

    private static DateTimeOffset TruncateToPostgresMicroseconds(DateTimeOffset value)
    {
        var utcTicks = value.UtcTicks;
        var truncatedTicks =
            utcTicks - (utcTicks % TelegramInboxClaimRepository.postgresMicrosecondTicks);
        return new DateTimeOffset(truncatedTicks, TimeSpan.Zero);
    }

    private static DateTimeOffset ComputeCheckedLeaseUntilUtc(
        DateTimeOffset nowUtc,
        TimeSpan leaseDuration
    )
    {
        var remainingTicks = DateTimeOffset.MaxValue.UtcTicks - nowUtc.UtcTicks;
        if (leaseDuration.Ticks > remainingTicks)
        {
            throw new ArgumentOutOfRangeException(
                nameof(leaseDuration),
                "LeaseDuration exceeds the maximum representable UTC timestamp."
            );
        }

        var leaseUntilTicks = checked(nowUtc.UtcTicks + leaseDuration.Ticks);
        return new DateTimeOffset(leaseUntilTicks, TimeSpan.Zero);
    }
}
