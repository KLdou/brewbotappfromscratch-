using BrewBotApp.Application.Communication.Telegram;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;

namespace BrewBotApp.Infrastructure.Repositories;

internal sealed class TelegramInboxBoundReader : ITelegramInboxBoundReader
{
    private readonly IUnitOfWork unitOfWork;
    private readonly BrewBotDbContext dbContext;
    private readonly TimeProvider timeProvider;
    private readonly ITelegramIdentityResolver identityResolver;

    public TelegramInboxBoundReader(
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

    public async Task<TelegramInboxBoundMessage?> TryReadAsync(
        string botKey,
        TelegramInboxBindReceipt receipt,
        CancellationToken cancellationToken = default
    )
    {
        TelegramInboxLockedRow.ValidateBotKey(botKey, nameof(botKey));
        cancellationToken.ThrowIfCancellationRequested();

        if (!TelegramInboxBoundVerification.IsValidReceipt(receipt))
        {
            return null;
        }

        TelegramInboxLockedRow.EnsureCleanScope(this.dbContext, receipt.Fence.InboxId, "read");

        await using var transaction = await this.unitOfWork.BeginTransactionAsync(
            cancellationToken
        );
        TelegramInboxLockedRow.EnsureActiveTransaction(this.dbContext, "read");

        using var lockedRow = await TelegramInboxLockedRow.LoadForUpdateAsync(
            this.dbContext,
            botKey,
            receipt.Fence.InboxId,
            cancellationToken
        );
        if (lockedRow is null)
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return null;
        }

        var verified = await TelegramInboxBoundVerification.TryVerifyLockedAsync(
            lockedRow.Row,
            botKey,
            receipt,
            this.timeProvider,
            this.identityResolver,
            cancellationToken
        );
        if (verified is null)
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return null;
        }

        await transaction.RollbackCleanAsync(cancellationToken);

        if (
            !TelegramInboxBoundVerification.IsFenceLive(
                lockedRow.Row,
                receipt.Fence,
                this.timeProvider
            )
        )
        {
            return null;
        }

        cancellationToken.ThrowIfCancellationRequested();

        return verified.BoundMessage;
    }
}
