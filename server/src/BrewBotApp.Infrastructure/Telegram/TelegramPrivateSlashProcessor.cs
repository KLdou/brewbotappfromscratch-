using System.Diagnostics.CodeAnalysis;
using BrewBotApp.Application.Communication.BrewDay;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Infrastructure.Telegram;

/// <summary>
/// Processes a stored Telegram inbox row through claim, bind, private message append, verified read-only slash execution, and optional transactional reply staging.
/// </summary>
internal sealed class TelegramPrivateSlashProcessor
{
    private readonly IServiceScopeFactory scopeFactory;
    private readonly TelegramSlashExecutor slashExecutor;

    public TelegramPrivateSlashProcessor(
        IServiceScopeFactory scopeFactory,
        TelegramSlashExecutor slashExecutor
    )
    {
        this.scopeFactory = scopeFactory ?? throw new ArgumentNullException(nameof(scopeFactory));
        this.slashExecutor =
            slashExecutor ?? throw new ArgumentNullException(nameof(slashExecutor));
    }

    public async Task<BrewDaySlashRouteResult?> TryProcessAsync(
        string botKey,
        Guid inboxId,
        TimeSpan leaseDuration,
        BrewDayReadTarget? target,
        bool inventoryGroupEnabled,
        CancellationToken cancellationToken = default
    )
    {
        var prepared = await this.TryClaimBindAndAppendAsync(
            botKey,
            inboxId,
            leaseDuration,
            cancellationToken
        );
        if (
            prepared is null
            || !TelegramPrivateSlashProcessor.CanDispatchAfterAppend(prepared.AppendReceipt)
        )
        {
            return null;
        }

        return await this.slashExecutor.TryExecuteAsync(
            botKey,
            prepared.BindReceipt,
            target,
            inventoryGroupEnabled,
            cancellationToken
        );
    }

    /// <summary>
    /// Processes a stored Telegram inbox row and atomically stages its formatted reply or completes a duplicate update.
    /// Returns <see langword="true"/> only when the staging store confirms the transaction committed; it never sends a message.
    /// </summary>
    public async Task<bool> TryProcessAndStageAsync(
        string botKey,
        Guid inboxId,
        TimeSpan leaseDuration,
        BrewDayReadTarget? target,
        bool inventoryGroupEnabled,
        CancellationToken cancellationToken = default
    )
    {
        var prepared = await this.TryClaimBindAndAppendAsync(
            botKey,
            inboxId,
            leaseDuration,
            cancellationToken
        );
        if (prepared is null)
        {
            return false;
        }

        if (
            prepared.AppendReceipt.Disposition
            == TelegramConversationAppendDisposition.DuplicateUpdate
        )
        {
            await using var duplicateScope = this.scopeFactory.CreateAsyncScope();
            var duplicateStore =
                duplicateScope.ServiceProvider.GetRequiredService<ITelegramSlashReplyStagingStore>();
            return await duplicateStore.TryCompleteDuplicateAsync(
                botKey,
                prepared.BindReceipt,
                prepared.AppendReceipt,
                cancellationToken
            );
        }

        var routeResult = await this.slashExecutor.TryExecuteAsync(
            botKey,
            prepared.BindReceipt,
            target,
            inventoryGroupEnabled,
            cancellationToken
        );
        cancellationToken.ThrowIfCancellationRequested();

        var plainText = TelegramSlashReplyFormatter.TryFormat(inboxId, routeResult);
        if (plainText is null)
        {
            return false;
        }

        await using var stageScope = this.scopeFactory.CreateAsyncScope();
        var stagingStore =
            stageScope.ServiceProvider.GetRequiredService<ITelegramSlashReplyStagingStore>();
        return await stagingStore.TryStageAsync(
            botKey,
            prepared.BindReceipt,
            prepared.AppendReceipt,
            plainText,
            cancellationToken
        );
    }

    private async Task<ClaimBindAppendResult?> TryClaimBindAndAppendAsync(
        string botKey,
        Guid inboxId,
        TimeSpan leaseDuration,
        CancellationToken cancellationToken
    )
    {
        TelegramPrivateSlashProcessor.ValidateArguments(botKey, inboxId, leaseDuration);
        cancellationToken.ThrowIfCancellationRequested();

        TelegramInboxLeaseFence? claimFence;
        await using (var claimScope = this.scopeFactory.CreateAsyncScope())
        {
            var claimRepository =
                claimScope.ServiceProvider.GetRequiredService<ITelegramInboxClaimRepository>();
            claimFence = await claimRepository.TryClaimAsync(
                botKey,
                inboxId,
                leaseDuration,
                cancellationToken
            );
        }

        cancellationToken.ThrowIfCancellationRequested();

        if (!TelegramPrivateSlashProcessor.IsValidClaimFence(claimFence, inboxId))
        {
            return null;
        }

        TelegramInboxBindReceipt? bindReceipt;
        await using (var bindScope = this.scopeFactory.CreateAsyncScope())
        {
            var bindRepository =
                bindScope.ServiceProvider.GetRequiredService<ITelegramInboxBindRepository>();
            bindReceipt = await bindRepository.TryBindAsync(botKey, claimFence, cancellationToken);
        }

        cancellationToken.ThrowIfCancellationRequested();

        if (!TelegramPrivateSlashProcessor.IsValidRefreshedBindReceipt(bindReceipt, claimFence))
        {
            return null;
        }

        TelegramConversationAppendReceipt? appendReceipt;
        await using (var appendScope = this.scopeFactory.CreateAsyncScope())
        {
            var appendRepository =
                appendScope.ServiceProvider.GetRequiredService<ITelegramConversationAppendRepository>();
            appendReceipt = await appendRepository.TryAppendPrivateAsync(
                botKey,
                bindReceipt,
                cancellationToken
            );
        }

        cancellationToken.ThrowIfCancellationRequested();

        if (!TelegramPrivateSlashProcessor.IsValidAppendReceipt(appendReceipt))
        {
            return null;
        }

        return new ClaimBindAppendResult(bindReceipt, appendReceipt);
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

    private static bool IsValidClaimFence(
        [NotNullWhen(true)] TelegramInboxLeaseFence? fence,
        Guid expectedInboxId
    ) =>
        fence is not null
        && fence.InboxId == expectedInboxId
        && fence.LeaseToken != Guid.Empty
        && fence.ConcurrencyVersion >= 1L
        && fence.LeaseUntil.Offset == TimeSpan.Zero;

    private static bool IsValidRefreshedBindReceipt(
        [NotNullWhen(true)] TelegramInboxBindReceipt? receipt,
        TelegramInboxLeaseFence claimFence
    ) =>
        TelegramInboxBoundVerification.IsValidReceipt(receipt)
        && receipt.Fence.InboxId == claimFence.InboxId
        && receipt.Fence.LeaseToken == claimFence.LeaseToken
        && receipt.Fence.ConcurrencyVersion > claimFence.ConcurrencyVersion
        && TelegramInboxLockedRow.TruncateToPostgresMicroseconds(receipt.Fence.LeaseUntil)
            == TelegramInboxLockedRow.TruncateToPostgresMicroseconds(claimFence.LeaseUntil);

    private static bool IsValidAppendReceipt(
        [NotNullWhen(true)] TelegramConversationAppendReceipt? receipt
    ) =>
        receipt is not null
        && receipt.MessageId != Guid.Empty
        && receipt.ConversationId != Guid.Empty
        && receipt.Disposition
            is TelegramConversationAppendDisposition.Inserted
                or TelegramConversationAppendDisposition.SameInbox
                or TelegramConversationAppendDisposition.DuplicateUpdate;

    private static bool CanDispatchAfterAppend(TelegramConversationAppendReceipt receipt) =>
        receipt.Disposition
            is TelegramConversationAppendDisposition.Inserted
                or TelegramConversationAppendDisposition.SameInbox;

    private sealed record ClaimBindAppendResult(
        TelegramInboxBindReceipt BindReceipt,
        TelegramConversationAppendReceipt AppendReceipt
    );
}
