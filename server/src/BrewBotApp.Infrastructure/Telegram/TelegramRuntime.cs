using System.Buffers;
using System.Security.Cryptography;

namespace BrewBotApp.Infrastructure.Telegram;

/// <summary>
/// Single-bot runtime boundary for authenticated bounded Telegram webhook ingress and single-flight
/// bounded dispatch passes over ephemeral per-lane cursors.
/// </summary>
internal sealed class TelegramRuntime : ITelegramRuntime
{
    private readonly string botKey;
    private readonly byte[] webhookSecretBytes;
    private readonly TelegramPrivateTextUpdateReceiver updateReceiver;
    private readonly TelegramDispatchPassRunner dispatchPassRunner;
    private int dispatchInFlight;
    private TelegramDispatchCursor? inboxCursor;
    private TelegramDispatchCursor? replyCursor;

    internal TelegramRuntime(
        string botKey,
        byte[] webhookSecretBytes,
        TelegramPrivateTextUpdateReceiver updateReceiver,
        TelegramDispatchPassRunner dispatchPassRunner
    )
    {
        this.botKey = botKey ?? throw new ArgumentNullException(nameof(botKey));
        this.webhookSecretBytes =
            webhookSecretBytes ?? throw new ArgumentNullException(nameof(webhookSecretBytes));
        this.updateReceiver =
            updateReceiver ?? throw new ArgumentNullException(nameof(updateReceiver));
        this.dispatchPassRunner =
            dispatchPassRunner ?? throw new ArgumentNullException(nameof(dispatchPassRunner));
    }

    public async Task<TelegramRuntimeReceiveOutcome> ReceiveAsync(
        string? secretTokenHeader,
        Stream body,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(body);
        cancellationToken.ThrowIfCancellationRequested();

        if (!this.IsWebhookSecretMatch(secretTokenHeader))
        {
            return TelegramRuntimeReceiveOutcome.Forbidden;
        }

        using var memory = new MemoryStream();
        var tooLarge = await TelegramRuntime
            .ReadBoundedBodyAsync(body, memory, cancellationToken)
            .ConfigureAwait(false);
        if (tooLarge)
        {
            return TelegramRuntimeReceiveOutcome.TooLarge;
        }

        var payload = ReadOnlyMemory<byte>.Empty;
        if (memory.Length > 0 && memory.TryGetBuffer(out var segment))
        {
            payload = new ReadOnlyMemory<byte>(segment.Array, segment.Offset, segment.Count);
        }

        var receipt = await this
            .updateReceiver.TryReceiveAsync(this.botKey, payload, cancellationToken)
            .ConfigureAwait(false);
        return receipt is null
            ? TelegramRuntimeReceiveOutcome.Ignored
            : TelegramRuntimeReceiveOutcome.Stored;
    }

    public async Task<TelegramRuntimeDispatchOutcome> DispatchOnceAsync(
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (Interlocked.CompareExchange(ref this.dispatchInFlight, 1, 0) != 0)
        {
            return TelegramRuntimeDispatchOutcome.Busy;
        }

        try
        {
            var request = new TelegramDispatchPassRequest(
                this.botKey,
                TelegramRuntimeConfiguration.DispatchBatchSize,
                TelegramRuntimeConfiguration.DispatchBatchSize,
                TelegramRuntimeConfiguration.DispatchLeaseDuration,
                TelegramRuntimeConfiguration.DispatchLeaseDuration,
                this.inboxCursor,
                this.replyCursor
            );

            var result = await this
                .dispatchPassRunner.RunPassAsync(request, cancellationToken)
                .ConfigureAwait(false);

            this.inboxCursor = result.NextInboxCursor;
            this.replyCursor = result.NextReplyCursor;

            var inboxDegraded = result.Inbox.DiscoveryFailed || result.Inbox.Failed > 0;
            var replyDegraded =
                result.Reply.DiscoveryFailed
                || result.Reply.Failed > 0
                || result.Reply.Ambiguous > 0
                || result.Reply.ReleasedForRetry > 0;

            return inboxDegraded || replyDegraded
                ? TelegramRuntimeDispatchOutcome.Degraded
                : TelegramRuntimeDispatchOutcome.Healthy;
        }
        finally
        {
            Interlocked.Exchange(ref this.dispatchInFlight, 0);
        }
    }

    public override string ToString() =>
        $"{nameof(TelegramRuntime)} {{ HasBotKey = true, BotKey = [redacted], HasWebhookSecret = true, WebhookSecret = [redacted] }}";

    private bool IsWebhookSecretMatch(string? headerValue)
    {
        if (
            headerValue is null
            || headerValue.Length == 0
            || headerValue.Length > TelegramRuntimeConfiguration.MaxWebhookSecretLength
        )
        {
            return false;
        }

        var allAscii = true;
        Span<byte> candidate = stackalloc byte[TelegramRuntimeConfiguration.MaxWebhookSecretLength];
        for (var i = 0; i < headerValue.Length; i++)
        {
            var ch = headerValue[i];
            if (ch > 0x7F)
            {
                allAscii = false;
                candidate[i] = 0;
            }
            else
            {
                candidate[i] = (byte)ch;
            }
        }

        var matches = CryptographicOperations.FixedTimeEquals(
            candidate[..headerValue.Length],
            this.webhookSecretBytes
        );
        return allAscii && matches;
    }

    private static async Task<bool> ReadBoundedBodyAsync(
        Stream body,
        MemoryStream destination,
        CancellationToken cancellationToken
    )
    {
        var buffer = ArrayPool<byte>.Shared.Rent(TelegramRuntimeConfiguration.ReadChunkBytes);
        try
        {
            var totalRead = 0;
            while (true)
            {
                var remaining = (TelegramRuntimeConfiguration.MaxWebhookBodyBytes + 1) - totalRead;
                var toRead = Math.Min(TelegramRuntimeConfiguration.ReadChunkBytes, remaining);
                var read = await body.ReadAsync(buffer.AsMemory(0, toRead), cancellationToken)
                    .ConfigureAwait(false);
                if (read == 0)
                {
                    return false;
                }

                if (read < 0 || read > toRead)
                {
                    throw new InvalidOperationException(
                        "Stream returned an invalid byte count during Telegram webhook read."
                    );
                }

                totalRead += read;
                if (totalRead > TelegramRuntimeConfiguration.MaxWebhookBodyBytes)
                {
                    return true;
                }

                destination.Write(buffer, 0, read);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer, clearArray: true);
        }
    }
}
