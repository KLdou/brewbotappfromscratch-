using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Infrastructure.Telegram;

/// <summary>
/// Accepts an already-authenticated Telegram Update UTF-8 JSON payload for a private text message
/// and quarantines it in the Telegram inbox without processing or replying.
/// </summary>
internal sealed class TelegramPrivateTextUpdateReceiver
{
    private const string privateChatType = "private";

    private static readonly HashSet<string> excludedMessageProperties = new(StringComparer.Ordinal)
    {
        "sender_chat",
        "business_connection_id",
        "sender_business_bot",
        "guest_query_id",
        "message_thread_id",
        "direct_messages_topic",
        "is_topic_message",
        "ephemeral_message_id",
        "receiver_user",
        "edit_date",
        "via_bot",
        "forward_origin",
        "is_from_offline",
    };

    private static readonly JsonReaderOptions readerOptions = new()
    {
        AllowTrailingCommas = false,
        CommentHandling = JsonCommentHandling.Disallow,
    };

    private readonly IServiceScopeFactory scopeFactory;

    public TelegramPrivateTextUpdateReceiver(IServiceScopeFactory scopeFactory)
    {
        this.scopeFactory = scopeFactory ?? throw new ArgumentNullException(nameof(scopeFactory));
    }

    public async Task<TelegramInboxReceiveReceipt?> TryReceiveAsync(
        string botKey,
        ReadOnlyMemory<byte> utf8Update,
        CancellationToken cancellationToken = default
    )
    {
        TelegramInboxLockedRow.ValidateBotKey(botKey, nameof(botKey));
        cancellationToken.ThrowIfCancellationRequested();

        var request = TelegramPrivateTextUpdateReceiver.TryParseUpdate(botKey, utf8Update.Span);
        if (request is null)
        {
            return null;
        }

        cancellationToken.ThrowIfCancellationRequested();

        await using var scope = this.scopeFactory.CreateAsyncScope();
        var receiver = scope.ServiceProvider.GetRequiredService<ITelegramInboxReceiver>();
        return await receiver.ReceiveAsync(request, cancellationToken);
    }

    private static TelegramInboxReceiveRequest? TryParseUpdate(
        string botKey,
        ReadOnlySpan<byte> utf8Json
    )
    {
        if (utf8Json.IsEmpty)
        {
            return null;
        }

        try
        {
            var reader = new Utf8JsonReader(
                utf8Json,
                TelegramPrivateTextUpdateReceiver.readerOptions
            );

            if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject)
            {
                return null;
            }

            var seen = new HashSet<string>(StringComparer.Ordinal);
            var hasUpdateId = false;
            var updateId = 0L;
            var hasMessage = false;
            ParsedMessage message = default;

            while (reader.Read())
            {
                if (reader.TokenType == JsonTokenType.EndObject)
                {
                    break;
                }

                if (
                    reader.TokenType != JsonTokenType.PropertyName
                    || !TelegramPrivateTextUpdateReceiver.TryReadStrictString(
                        ref reader,
                        out var propertyName
                    )
                    || !seen.Add(propertyName)
                    || !reader.Read()
                )
                {
                    return null;
                }

                switch (propertyName)
                {
                    case "update_id":
                        if (
                            !TelegramPrivateTextUpdateReceiver.TryReadNonNegativeInt64(
                                ref reader,
                                out updateId
                            )
                        )
                        {
                            return null;
                        }

                        hasUpdateId = true;
                        break;

                    case "message":
                        if (
                            !TelegramPrivateTextUpdateReceiver.TryReadMessage(
                                ref reader,
                                out message
                            )
                        )
                        {
                            return null;
                        }

                        hasMessage = true;
                        break;

                    default:
                        return null;
                }
            }

            if (reader.TokenType != JsonTokenType.EndObject || !hasUpdateId || !hasMessage)
            {
                return null;
            }

            if (reader.Read())
            {
                return null;
            }

            if (message.ChatId != message.FromId)
            {
                return null;
            }

            return new TelegramInboxReceiveRequest(
                botKey,
                updateId,
                message.FromId,
                message.ChatId,
                message.MessageId,
                message.Text
            );
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static bool TryReadMessage(ref Utf8JsonReader reader, out ParsedMessage message)
    {
        message = default;
        if (reader.TokenType != JsonTokenType.StartObject)
        {
            return false;
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var hasMessageId = false;
        var messageId = 0L;
        var hasChat = false;
        var chatId = 0L;
        var hasFrom = false;
        var fromId = 0L;
        string? text = null;

        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.EndObject)
            {
                if (!hasMessageId || !hasChat || !hasFrom || text is null)
                {
                    return false;
                }

                message = new ParsedMessage(messageId, chatId, fromId, text);
                return true;
            }

            if (
                reader.TokenType != JsonTokenType.PropertyName
                || !TelegramPrivateTextUpdateReceiver.TryReadStrictString(
                    ref reader,
                    out var propertyName
                )
                || !seen.Add(propertyName)
                || TelegramPrivateTextUpdateReceiver.excludedMessageProperties.Contains(
                    propertyName
                )
                || !reader.Read()
            )
            {
                return false;
            }

            switch (propertyName)
            {
                case "message_id":
                    if (
                        !TelegramPrivateTextUpdateReceiver.TryReadPositiveInt64(
                            ref reader,
                            out messageId
                        )
                    )
                    {
                        return false;
                    }

                    hasMessageId = true;
                    break;

                case "chat":
                    if (!TelegramPrivateTextUpdateReceiver.TryReadChat(ref reader, out chatId))
                    {
                        return false;
                    }

                    hasChat = true;
                    break;

                case "from":
                    if (!TelegramPrivateTextUpdateReceiver.TryReadFrom(ref reader, out fromId))
                    {
                        return false;
                    }

                    hasFrom = true;
                    break;

                case "text":
                    if (
                        reader.TokenType != JsonTokenType.String
                        || !TelegramPrivateTextUpdateReceiver.TryReadStrictString(
                            ref reader,
                            out var decodedText
                        )
                        || string.IsNullOrWhiteSpace(decodedText)
                        || decodedText.Contains('\0', StringComparison.Ordinal)
                    )
                    {
                        return false;
                    }

                    text = decodedText;
                    break;

                default:
                    if (!reader.TrySkip())
                    {
                        return false;
                    }

                    break;
            }
        }

        return false;
    }

    private static bool TryReadChat(ref Utf8JsonReader reader, out long chatId)
    {
        chatId = 0L;
        if (reader.TokenType != JsonTokenType.StartObject)
        {
            return false;
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var hasId = false;
        var hasPrivateType = false;

        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.EndObject)
            {
                return hasId && hasPrivateType;
            }

            if (
                reader.TokenType != JsonTokenType.PropertyName
                || !TelegramPrivateTextUpdateReceiver.TryReadStrictString(
                    ref reader,
                    out var propertyName
                )
                || !seen.Add(propertyName)
                || !reader.Read()
            )
            {
                return false;
            }

            switch (propertyName)
            {
                case "id":
                    if (
                        !TelegramPrivateTextUpdateReceiver.TryReadPositiveInt64(
                            ref reader,
                            out chatId
                        )
                    )
                    {
                        return false;
                    }

                    hasId = true;
                    break;

                case "type":
                    if (
                        reader.TokenType != JsonTokenType.String
                        || !TelegramPrivateTextUpdateReceiver.TryReadStrictString(
                            ref reader,
                            out var chatType
                        )
                        || !string.Equals(
                            chatType,
                            TelegramPrivateTextUpdateReceiver.privateChatType,
                            StringComparison.Ordinal
                        )
                    )
                    {
                        return false;
                    }

                    hasPrivateType = true;
                    break;

                default:
                    if (!reader.TrySkip())
                    {
                        return false;
                    }

                    break;
            }
        }

        return false;
    }

    private static bool TryReadFrom(ref Utf8JsonReader reader, out long fromId)
    {
        fromId = 0L;
        if (reader.TokenType != JsonTokenType.StartObject)
        {
            return false;
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var hasId = false;
        var hasNonBotFlag = false;

        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.EndObject)
            {
                return hasId && hasNonBotFlag;
            }

            if (
                reader.TokenType != JsonTokenType.PropertyName
                || !TelegramPrivateTextUpdateReceiver.TryReadStrictString(
                    ref reader,
                    out var propertyName
                )
                || !seen.Add(propertyName)
                || !reader.Read()
            )
            {
                return false;
            }

            switch (propertyName)
            {
                case "id":
                    if (
                        !TelegramPrivateTextUpdateReceiver.TryReadPositiveInt64(
                            ref reader,
                            out fromId
                        )
                    )
                    {
                        return false;
                    }

                    hasId = true;
                    break;

                case "is_bot":
                    if (reader.TokenType != JsonTokenType.False)
                    {
                        return false;
                    }

                    hasNonBotFlag = true;
                    break;

                default:
                    if (!reader.TrySkip())
                    {
                        return false;
                    }

                    break;
            }
        }

        return false;
    }

    private static bool TryReadNonNegativeInt64(ref Utf8JsonReader reader, out long value)
    {
        if (
            reader.TokenType != JsonTokenType.Number
            || reader.ValueSpan.IsEmpty
            || reader.ValueSpan[0] == (byte)'-'
            || !reader.TryGetInt64(out value)
            || value < 0L
        )
        {
            value = 0L;
            return false;
        }

        return true;
    }

    private static bool TryReadPositiveInt64(ref Utf8JsonReader reader, out long value)
    {
        if (
            !TelegramPrivateTextUpdateReceiver.TryReadNonNegativeInt64(ref reader, out value)
            || value <= 0L
        )
        {
            value = 0L;
            return false;
        }

        return true;
    }

    private static bool TryReadStrictString(
        ref Utf8JsonReader reader,
        [NotNullWhen(true)] out string? value
    )
    {
        try
        {
            value = reader.GetString();
            return value is not null;
        }
        catch (InvalidOperationException)
        {
            value = null;
            return false;
        }
    }

    private readonly record struct ParsedMessage(
        long MessageId,
        long ChatId,
        long FromId,
        string Text
    );
}
