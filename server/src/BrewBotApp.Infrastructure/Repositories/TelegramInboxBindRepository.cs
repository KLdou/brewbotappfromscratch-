using BrewBotApp.Application.Communication.Telegram;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;

namespace BrewBotApp.Infrastructure.Repositories;

internal sealed class TelegramInboxBindRepository : ITelegramInboxBindRepository
{
    private readonly IUnitOfWork unitOfWork;
    private readonly BrewBotDbContext dbContext;
    private readonly TimeProvider timeProvider;
    private readonly ITelegramIdentityResolver identityResolver;

    public TelegramInboxBindRepository(
        IUnitOfWork unitOfWork,
        BrewBotDbContext dbContext,
        TimeProvider timeProvider,
        ITelegramIdentityResolver identityResolver
    )
    {
        this.unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
        this.dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        this.timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
        this.identityResolver =
            identityResolver ?? throw new ArgumentNullException(nameof(identityResolver));
    }

    public async Task<TelegramInboxBindReceipt?> TryBindAsync(
        string botKey,
        TelegramInboxLeaseFence fence,
        CancellationToken cancellationToken = default
    )
    {
        TelegramInboxLockedRow.ValidateBotKey(botKey, nameof(botKey));
        TelegramInboxBindRepository.ValidateFence(fence);
        cancellationToken.ThrowIfCancellationRequested();

        TelegramInboxLockedRow.EnsureCleanScope(this.dbContext, fence.InboxId, "bind");

        await using var transaction = await this.unitOfWork.BeginTransactionAsync(
            cancellationToken
        );
        TelegramInboxLockedRow.EnsureActiveTransaction(this.dbContext, "bind");

        using var lockedRow = await TelegramInboxLockedRow.LoadForUpdateAsync(
            this.dbContext,
            botKey,
            fence.InboxId,
            cancellationToken
        );
        if (lockedRow is null)
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return null;
        }

        var row = lockedRow.Row;
        var lockNowUtc = TelegramInboxLockedRow.TruncateToPostgresMicroseconds(
            this.timeProvider.GetUtcNow()
        );
        if (
            !TelegramInboxLeaseTransitions.HasLiveMatchingFence(
                row,
                fence,
                lockNowUtc,
                out _,
                out var originalDeadlineUtc
            )
        )
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return null;
        }

        if (
            !row.TelegramUserId.HasValue
            || row.TelegramUserId.Value <= 0L
            || !row.ChatId.HasValue
            || row.ChatId.Value != row.TelegramUserId.Value
        )
        {
            return await this.RejectAndCommitAsync(
                transaction,
                row,
                fence,
                lockNowUtc,
                originalDeadlineUtc,
                cancellationToken
            );
        }

        var senderUserId = row.TelegramUserId.Value;
        var identityLink = await this.identityResolver.ResolveAsync(
            senderUserId,
            cancellationToken
        );

        var postResolveNowUtc = TelegramInboxLockedRow.TruncateToPostgresMicroseconds(
            this.timeProvider.GetUtcNow()
        );
        if (
            !TelegramInboxLeaseTransitions.HasLiveMatchingFence(
                row,
                fence,
                postResolveNowUtc,
                out _,
                out var postResolveDeadlineUtc
            )
        )
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return null;
        }

        if (
            identityLink is null
            || identityLink.UserId == Guid.Empty
            || identityLink.IdentityId == Guid.Empty
            || (row.VerifiedUserId.HasValue && row.VerifiedUserId.Value != identityLink.UserId)
        )
        {
            return await this.RejectAndCommitAsync(
                transaction,
                row,
                fence,
                postResolveNowUtc,
                postResolveDeadlineUtc,
                cancellationToken
            );
        }

        if (
            !TelegramInboxLeaseTransitions.TryBind(
                row,
                fence,
                senderUserId,
                identityLink,
                postResolveNowUtc,
                out var refreshedFence
            )
        )
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return null;
        }

        this.dbContext.ChangeTracker.DetectChanges();
        if (
            !await transaction.TryCommitBeforeAsync(
                postResolveDeadlineUtc,
                this.timeProvider,
                cancellationToken
            )
        )
        {
            return null;
        }

        return new TelegramInboxBindReceipt(
            refreshedFence,
            identityLink.UserId,
            identityLink.IdentityId
        );
    }

    private async Task<TelegramInboxBindReceipt?> RejectAndCommitAsync(
        IUnitOfWorkTransaction transaction,
        TelegramInboxRow row,
        TelegramInboxLeaseFence fence,
        DateTimeOffset nowUtc,
        DateTimeOffset originalDeadlineUtc,
        CancellationToken cancellationToken
    )
    {
        if (!TelegramInboxLeaseTransitions.TryReject(row, fence, nowUtc))
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return null;
        }

        this.dbContext.ChangeTracker.DetectChanges();
        await transaction.TryCommitBeforeAsync(
            originalDeadlineUtc,
            this.timeProvider,
            cancellationToken
        );
        return null;
    }

    private static void ValidateFence(TelegramInboxLeaseFence fence)
    {
        ArgumentNullException.ThrowIfNull(fence);

        if (fence.InboxId == Guid.Empty)
        {
            throw new ArgumentException("Fence InboxId must not be empty.", nameof(fence));
        }

        if (fence.LeaseToken == Guid.Empty)
        {
            throw new ArgumentException("Fence LeaseToken must not be empty.", nameof(fence));
        }

        if (fence.ConcurrencyVersion < 1L)
        {
            throw new ArgumentOutOfRangeException(
                nameof(fence),
                "Fence ConcurrencyVersion must be positive."
            );
        }

        if (fence.LeaseUntil.Offset != TimeSpan.Zero)
        {
            throw new ArgumentException("Fence LeaseUntil must be a UTC timestamp.", nameof(fence));
        }
    }
}
