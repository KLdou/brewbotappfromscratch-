using System.Diagnostics.CodeAnalysis;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Infrastructure.Telegram;

internal sealed record TelegramPrivateTextPreparationResult(
    TelegramInboxBindReceipt BindReceipt,
    TelegramConversationAppendReceipt AppendReceipt
);

/// <summary>
/// Shared validated claim, bind, and private append preparation sequence for Telegram inbox processing.
/// </summary>
internal static class TelegramPrivateTextPreparation
{
    public static async Task<TelegramPrivateTextPreparationResult?> TryClaimBindAndAppendAsync(
        IServiceScopeFactory scopeFactory,
        string botKey,
        Guid inboxId,
        TimeSpan leaseDuration,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(scopeFactory);
        TelegramPrivateTextPreparation.ValidateArguments(botKey, inboxId, leaseDuration);
        cancellationToken.ThrowIfCancellationRequested();

        TelegramInboxLeaseFence? claimFence;
        await using (var claimScope = scopeFactory.CreateAsyncScope())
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

        if (!TelegramPrivateTextPreparation.IsValidClaimFence(claimFence, inboxId))
        {
            return null;
        }

        TelegramInboxBindReceipt? bindReceipt;
        await using (var bindScope = scopeFactory.CreateAsyncScope())
        {
            var bindRepository =
                bindScope.ServiceProvider.GetRequiredService<ITelegramInboxBindRepository>();
            bindReceipt = await bindRepository.TryBindAsync(botKey, claimFence, cancellationToken);
        }

        cancellationToken.ThrowIfCancellationRequested();

        if (!TelegramPrivateTextPreparation.IsValidRefreshedBindReceipt(bindReceipt, claimFence))
        {
            return null;
        }

        TelegramConversationAppendReceipt? appendReceipt;
        await using (var appendScope = scopeFactory.CreateAsyncScope())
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

        if (!TelegramPrivateTextPreparation.IsValidAppendReceipt(appendReceipt))
        {
            return null;
        }

        return new TelegramPrivateTextPreparationResult(bindReceipt, appendReceipt);
    }

    public static bool CanDispatchAfterAppend(TelegramConversationAppendReceipt receipt) =>
        receipt.Disposition
            is TelegramConversationAppendDisposition.Inserted
                or TelegramConversationAppendDisposition.SameInbox;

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
}
