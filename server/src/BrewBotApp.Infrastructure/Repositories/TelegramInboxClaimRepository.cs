using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;

namespace BrewBotApp.Infrastructure.Repositories;

internal sealed class TelegramInboxClaimRepository : ITelegramInboxClaimRepository
{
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

        TelegramInboxLockedRow.EnsureCleanScope(this.dbContext, inboxId, "claim");

        await using var transaction = await this.unitOfWork.BeginTransactionAsync(
            cancellationToken
        );
        TelegramInboxLockedRow.EnsureActiveTransaction(this.dbContext, "claim");

        using var lockedRow = await TelegramInboxLockedRow.LoadForUpdateAsync(
            this.dbContext,
            botKey,
            inboxId,
            cancellationToken
        );
        if (lockedRow is null)
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return null;
        }

        var row = lockedRow.Row;
        var nowUtc = TelegramInboxLockedRow.TruncateToPostgresMicroseconds(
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
            return null;
        }

        return fence;
    }

    private static void ValidateArguments(string botKey, Guid inboxId, TimeSpan leaseDuration)
    {
        TelegramInboxLockedRow.ValidateBotKey(botKey, nameof(botKey));

        if (inboxId == Guid.Empty)
        {
            throw new ArgumentException("InboxId must not be empty.", nameof(inboxId));
        }

        if (leaseDuration.Ticks < TelegramInboxLockedRow.PostgresMicrosecondTicks)
        {
            throw new ArgumentOutOfRangeException(
                nameof(leaseDuration),
                "LeaseDuration must be positive and at least one microsecond."
            );
        }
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
