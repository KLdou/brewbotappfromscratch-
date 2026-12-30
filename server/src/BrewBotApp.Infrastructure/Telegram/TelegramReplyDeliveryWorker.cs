using System.Diagnostics.CodeAnalysis;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Infrastructure.Telegram;

/// <summary>
/// Executes a single fenced offline Telegram reply delivery attempt using fresh async scopes for
/// each store operation and never holding a scope across the sender call.
/// </summary>
internal sealed class TelegramReplyDeliveryWorker
{
    private readonly IServiceScopeFactory scopeFactory;
    private readonly ITelegramPlainTextSender sender;
    private readonly TimeProvider timeProvider;

    public TelegramReplyDeliveryWorker(
        IServiceScopeFactory scopeFactory,
        ITelegramPlainTextSender sender,
        TimeProvider timeProvider
    )
    {
        this.scopeFactory = scopeFactory ?? throw new ArgumentNullException(nameof(scopeFactory));
        this.sender = sender ?? throw new ArgumentNullException(nameof(sender));
        this.timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
    }

    public async Task<TelegramReplyDeliveryOutcome> TryDeliverAsync(
        string botKey,
        Guid messageId,
        TimeSpan leaseDuration,
        CancellationToken cancellationToken = default
    )
    {
        TelegramReplyDeliveryWorker.ValidateArguments(botKey, messageId, leaseDuration);
        cancellationToken.ThrowIfCancellationRequested();

        var claimFence = await this.ClaimAsync(botKey, messageId, leaseDuration, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();

        if (
            !TelegramReplyDeliveryWorker.IsValidFence(claimFence, messageId)
            || !this.IsFenceLive(claimFence)
        )
        {
            return TelegramReplyDeliveryOutcome.Unavailable;
        }

        var readResult = await this.ReadForSendAsync(botKey, claimFence, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();

        if (readResult is null)
        {
            return TelegramReplyDeliveryOutcome.Unavailable;
        }

        switch (readResult.Status)
        {
            case TelegramReplyDeliveryReadStatus.AccessLost:
                if (readResult.Snapshot is not null || !this.IsFenceLive(claimFence))
                {
                    return TelegramReplyDeliveryOutcome.Unavailable;
                }

                var suppressed = await this.SuppressAsync(botKey, claimFence, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                return suppressed
                    ? TelegramReplyDeliveryOutcome.Suppressed
                    : TelegramReplyDeliveryOutcome.Unavailable;

            case TelegramReplyDeliveryReadStatus.Ready:
                if (
                    !TelegramReplyDeliveryWorker.IsValidSnapshot(
                        readResult.Snapshot,
                        botKey,
                        claimFence
                    )
                )
                {
                    return TelegramReplyDeliveryOutcome.Unavailable;
                }

                break;

            case TelegramReplyDeliveryReadStatus.Unavailable:
            default:
                return TelegramReplyDeliveryOutcome.Unavailable;
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (!this.IsFenceLive(claimFence))
        {
            return TelegramReplyDeliveryOutcome.Unavailable;
        }

        var snapshot = readResult.Snapshot!;
        var sendRequest = new TelegramPlainTextSendRequest(
            snapshot.BotKey,
            snapshot.ChatId,
            snapshot.PlainText
        )
        {
            CorrelationId = snapshot.InboxId,
        };

        TelegramPlainTextSendResult? sendResult;
        try
        {
            sendResult = await this.sender.SendPlainTextAsync(sendRequest, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return TelegramReplyDeliveryOutcome.Ambiguous;
        }
        catch (Exception)
        {
            return TelegramReplyDeliveryOutcome.Ambiguous;
        }

        if (sendResult is null)
        {
            return TelegramReplyDeliveryOutcome.Ambiguous;
        }

        if (
            sendResult.Status == TelegramPlainTextSendStatus.Sent
            && sendResult.TelegramMessageId is > 0L
        )
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!this.IsFenceLive(claimFence))
            {
                return TelegramReplyDeliveryOutcome.Ambiguous;
            }

            return await this.TryFinalizeSentAsync(
                botKey,
                claimFence,
                sendResult.TelegramMessageId.Value,
                cancellationToken
            );
        }

        if (
            sendResult.Status == TelegramPlainTextSendStatus.RetryableNotSent
            && !sendResult.TelegramMessageId.HasValue
        )
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!this.IsFenceLive(claimFence))
            {
                return TelegramReplyDeliveryOutcome.Ambiguous;
            }

            return await this.TryFinalizeRetryReleaseAsync(botKey, claimFence, cancellationToken);
        }

        return TelegramReplyDeliveryOutcome.Ambiguous;
    }

    private async Task<TelegramReplyDeliveryLeaseFence?> ClaimAsync(
        string botKey,
        Guid messageId,
        TimeSpan leaseDuration,
        CancellationToken cancellationToken
    )
    {
        try
        {
            await using var scope = this.scopeFactory.CreateAsyncScope();
            var store = scope.ServiceProvider.GetRequiredService<ITelegramReplyDeliveryStore>();
            return await store.TryClaimAsync(botKey, messageId, leaseDuration, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            cancellationToken.ThrowIfCancellationRequested();
            throw;
        }
    }

    private async Task<TelegramReplyDeliveryReadResult?> ReadForSendAsync(
        string botKey,
        TelegramReplyDeliveryLeaseFence claimFence,
        CancellationToken cancellationToken
    )
    {
        try
        {
            await using var scope = this.scopeFactory.CreateAsyncScope();
            var store = scope.ServiceProvider.GetRequiredService<ITelegramReplyDeliveryStore>();
            return await store.ReadForSendAsync(botKey, claimFence, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            cancellationToken.ThrowIfCancellationRequested();
            throw;
        }
    }

    private async Task<bool> SuppressAsync(
        string botKey,
        TelegramReplyDeliveryLeaseFence claimFence,
        CancellationToken cancellationToken
    )
    {
        try
        {
            await using var scope = this.scopeFactory.CreateAsyncScope();
            var store = scope.ServiceProvider.GetRequiredService<ITelegramReplyDeliveryStore>();
            return await store.TrySuppressAsync(botKey, claimFence, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            cancellationToken.ThrowIfCancellationRequested();
            throw;
        }
    }

    private async Task<TelegramReplyDeliveryOutcome> TryFinalizeSentAsync(
        string botKey,
        TelegramReplyDeliveryLeaseFence claimFence,
        long telegramMessageId,
        CancellationToken cancellationToken
    )
    {
        try
        {
            await using var scope = this.scopeFactory.CreateAsyncScope();
            var store = scope.ServiceProvider.GetRequiredService<ITelegramReplyDeliveryStore>();
            var marked = await store.TryMarkSentAsync(
                botKey,
                claimFence,
                telegramMessageId,
                cancellationToken
            );
            return marked
                ? TelegramReplyDeliveryOutcome.Sent
                : TelegramReplyDeliveryOutcome.Ambiguous;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return TelegramReplyDeliveryOutcome.Ambiguous;
        }
        catch (Exception)
        {
            return TelegramReplyDeliveryOutcome.Ambiguous;
        }
    }

    private async Task<TelegramReplyDeliveryOutcome> TryFinalizeRetryReleaseAsync(
        string botKey,
        TelegramReplyDeliveryLeaseFence claimFence,
        CancellationToken cancellationToken
    )
    {
        try
        {
            await using var scope = this.scopeFactory.CreateAsyncScope();
            var store = scope.ServiceProvider.GetRequiredService<ITelegramReplyDeliveryStore>();
            var released = await store.TryReleaseForRetryAsync(
                botKey,
                claimFence,
                cancellationToken
            );
            return released
                ? TelegramReplyDeliveryOutcome.ReleasedForRetry
                : TelegramReplyDeliveryOutcome.Ambiguous;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return TelegramReplyDeliveryOutcome.Ambiguous;
        }
        catch (Exception)
        {
            return TelegramReplyDeliveryOutcome.Ambiguous;
        }
    }

    private bool IsFenceLive(TelegramReplyDeliveryLeaseFence fence)
    {
        var now = this.timeProvider.GetUtcNow();
        if (now.Offset != TimeSpan.Zero)
        {
            return false;
        }

        return TelegramInboxLockedRow.TruncateToPostgresMicroseconds(now)
            < TelegramInboxLockedRow.TruncateToPostgresMicroseconds(fence.LeaseUntil);
    }

    private static void ValidateArguments(string botKey, Guid messageId, TimeSpan leaseDuration)
    {
        TelegramInboxLockedRow.ValidateBotKey(botKey, nameof(botKey));

        if (messageId == Guid.Empty)
        {
            throw new ArgumentException("MessageId must not be empty.", nameof(messageId));
        }

        if (leaseDuration.Ticks < TelegramInboxLockedRow.PostgresMicrosecondTicks)
        {
            throw new ArgumentOutOfRangeException(
                nameof(leaseDuration),
                "LeaseDuration must be positive and at least one microsecond."
            );
        }
    }

    private static bool IsValidFence(
        [NotNullWhen(true)] TelegramReplyDeliveryLeaseFence? fence,
        Guid expectedMessageId
    ) =>
        fence is not null
        && fence.MessageId == expectedMessageId
        && fence.Version >= 1L
        && fence.Version < long.MaxValue
        && fence.LeaseToken != Guid.Empty
        && fence.LeaseUntil.Offset == TimeSpan.Zero;

    private static bool IsValidSnapshot(
        [NotNullWhen(true)] TelegramReplyDeliverySnapshot? snapshot,
        string expectedBotKey,
        TelegramReplyDeliveryLeaseFence expectedFence
    )
    {
        if (
            snapshot is null
            || !string.Equals(snapshot.BotKey, expectedBotKey, StringComparison.Ordinal)
            || snapshot.Fence is null
            || snapshot.Fence.MessageId != expectedFence.MessageId
            || snapshot.Fence.Version != expectedFence.Version
            || snapshot.Fence.LeaseToken != expectedFence.LeaseToken
            || snapshot.Fence.LeaseUntil.Offset != TimeSpan.Zero
            || TelegramInboxLockedRow.TruncateToPostgresMicroseconds(snapshot.Fence.LeaseUntil)
                != TelegramInboxLockedRow.TruncateToPostgresMicroseconds(expectedFence.LeaseUntil)
            || snapshot.InboxId == Guid.Empty
            || snapshot.ChatId <= 0L
            || snapshot.SenderUserId <= 0L
            || snapshot.ChatId != snapshot.SenderUserId
        )
        {
            return false;
        }

        return TelegramReplyDeliveryWorker.IsValidPlainText(snapshot.PlainText);
    }

    private static bool IsValidPlainText(string? plainText)
    {
        if (
            string.IsNullOrWhiteSpace(plainText)
            || plainText.Length > TelegramSlashReplyFormatter.MaxMessageUtf16Length
            || plainText.Contains('\0', StringComparison.Ordinal)
        )
        {
            return false;
        }

        for (var i = 0; i < plainText.Length; i++)
        {
            var ch = plainText[i];
            if (char.IsHighSurrogate(ch))
            {
                if (i + 1 >= plainText.Length || !char.IsLowSurrogate(plainText[i + 1]))
                {
                    return false;
                }

                i++;
            }
            else if (char.IsLowSurrogate(ch))
            {
                return false;
            }
        }

        return true;
    }
}
