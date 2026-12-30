using System.Text.Json;
using System.Text.Unicode;
using BrewBotApp.Infrastructure.Repositories;

namespace BrewBotApp.Infrastructure.Telegram;

/// <summary>Encodes a private plain-text send and verifies evidence of acceptance from Telegram.</summary>
internal static class TelegramSendMessageCodec
{
    private const int maxResponseBytes = 64 * 1024;
    private const int maxResponseDepth = 16;
    private static readonly TelegramPlainTextSendResult ambiguousResult = new(
        TelegramPlainTextSendStatus.Ambiguous,
        null
    );

    public static byte[] Encode(TelegramPlainTextSendRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        TelegramInboxLockedRow.ValidateBotKey(request.BotKey, nameof(request.BotKey));
        if (
            request.CorrelationId == Guid.Empty
            || request.ChatId <= 0
            || !TelegramPlainTextSendRequest.IsValidPlainText(request.PlainText)
        )
        {
            throw new ArgumentException(
                "Invalid Telegram plain-text send request.",
                nameof(request)
            );
        }

        return JsonSerializer.SerializeToUtf8Bytes(
            new
            {
                chat_id = request.ChatId,
                text = request.PlainText,
                link_preview_options = new { is_disabled = true },
            }
        );
    }

    public static TelegramPlainTextSendResult Decode(
        long expectedChatId,
        int httpStatusCode,
        ReadOnlyMemory<byte> utf8Json
    )
    {
        if (
            expectedChatId <= 0
            || httpStatusCode != 200
            || utf8Json.IsEmpty
            || utf8Json.Length > TelegramSendMessageCodec.maxResponseBytes
            || !Utf8.IsValid(utf8Json.Span)
        )
        {
            return TelegramSendMessageCodec.ambiguousResult;
        }

        try
        {
            using var json = JsonDocument.Parse(
                utf8Json,
                new JsonDocumentOptions { MaxDepth = TelegramSendMessageCodec.maxResponseDepth }
            );
            var root = json.RootElement;
            if (
                root.ValueKind != JsonValueKind.Object
                || root.TryGetProperty("error_code", out _)
                || !TryGetUniqueProperty(root, "ok", out var ok)
                || ok.ValueKind != JsonValueKind.True
                || !TryGetUniqueProperty(root, "result", out var result)
                || result.ValueKind != JsonValueKind.Object
                || !TryGetUniqueProperty(result, "message_id", out var messageIdValue)
                || messageIdValue.ValueKind != JsonValueKind.Number
                || !messageIdValue.TryGetInt64(out var messageId)
                || messageId <= 0
                || !TryGetUniqueProperty(result, "chat", out var chat)
                || chat.ValueKind != JsonValueKind.Object
                || !TryGetUniqueProperty(chat, "type", out var type)
                || type.ValueKind != JsonValueKind.String
                || !type.ValueEquals("private"u8)
                || !TryGetUniqueProperty(chat, "id", out var chatIdValue)
                || chatIdValue.ValueKind != JsonValueKind.Number
                || !chatIdValue.TryGetInt64(out var chatId)
                || chatId != expectedChatId
            )
            {
                return TelegramSendMessageCodec.ambiguousResult;
            }

            return new TelegramPlainTextSendResult(TelegramPlainTextSendStatus.Sent, messageId);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            // JSON parsing and comparisons can fail on malformed values; do not expose details.
            return TelegramSendMessageCodec.ambiguousResult;
        }
    }

    public static async Task<TelegramPlainTextSendResult> DecodeAsync(
        long expectedChatId,
        int httpStatusCode,
        Stream body,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(body);
        cancellationToken.ThrowIfCancellationRequested();

        if (expectedChatId <= 0 || httpStatusCode != 200)
        {
            return TelegramSendMessageCodec.ambiguousResult;
        }

        var buffer = new byte[TelegramSendMessageCodec.maxResponseBytes + 1];
        var totalRead = 0;

        try
        {
            while (totalRead <= TelegramSendMessageCodec.maxResponseBytes)
            {
                var bytesRead = await body.ReadAsync(
                        buffer.AsMemory(
                            totalRead,
                            TelegramSendMessageCodec.maxResponseBytes + 1 - totalRead
                        ),
                        cancellationToken
                    )
                    .ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
                if (bytesRead == 0)
                {
                    break;
                }

                totalRead += bytesRead;
            }
        }
        catch (Exception ex) when (ex is IOException or HttpRequestException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            // Do not expose raw transport error details or retry sends.
            return TelegramSendMessageCodec.ambiguousResult;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // Timeout or cancellation unrelated to the caller is ambiguous; caller cancellation propagates.
            return TelegramSendMessageCodec.ambiguousResult;
        }

        if (totalRead > TelegramSendMessageCodec.maxResponseBytes)
        {
            return TelegramSendMessageCodec.ambiguousResult;
        }

        return Decode(expectedChatId, httpStatusCode, buffer.AsMemory(0, totalRead));
    }

    private static bool TryGetUniqueProperty(JsonElement obj, string name, out JsonElement value)
    {
        value = default;
        foreach (var property in obj.EnumerateObject())
        {
            if (!property.NameEquals(name))
            {
                continue;
            }

            if (value.ValueKind != JsonValueKind.Undefined)
            {
                return false;
            }

            value = property.Value;
        }

        return value.ValueKind != JsonValueKind.Undefined;
    }
}
