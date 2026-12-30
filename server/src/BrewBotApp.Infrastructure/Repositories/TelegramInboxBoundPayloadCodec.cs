using System.Diagnostics.CodeAnalysis;
using System.Text.Json;

namespace BrewBotApp.Infrastructure.Repositories;

internal static class TelegramInboxBoundPayloadCodec
{
    private const string messageIdPropertyName = "message_id";
    private const string textPropertyName = "text";

    internal static bool TryDecode(
        JsonDocument? rawUpdate,
        out long telegramMessageId,
        [NotNullWhen(true)] out string? text
    )
    {
        telegramMessageId = 0L;
        text = null;

        if (rawUpdate is null)
        {
            return false;
        }

        var root = rawUpdate.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        var hasMessageId = false;
        var hasText = false;
        var parsedMessageId = 0L;
        string? parsedText = null;

        foreach (var property in root.EnumerateObject())
        {
            if (
                string.Equals(
                    property.Name,
                    TelegramInboxBoundPayloadCodec.messageIdPropertyName,
                    StringComparison.Ordinal
                )
            )
            {
                if (
                    hasMessageId
                    || property.Value.ValueKind != JsonValueKind.Number
                    || !property.Value.TryGetInt64(out parsedMessageId)
                    || parsedMessageId <= 0L
                )
                {
                    return false;
                }

                hasMessageId = true;
            }
            else if (
                string.Equals(
                    property.Name,
                    TelegramInboxBoundPayloadCodec.textPropertyName,
                    StringComparison.Ordinal
                )
            )
            {
                if (hasText || property.Value.ValueKind != JsonValueKind.String)
                {
                    return false;
                }

                parsedText = property.Value.GetString();
                if (
                    string.IsNullOrWhiteSpace(parsedText)
                    || parsedText.Contains('\0', StringComparison.Ordinal)
                )
                {
                    return false;
                }

                hasText = true;
            }
            else
            {
                return false;
            }
        }

        if (!hasMessageId || !hasText || parsedText is null)
        {
            return false;
        }

        telegramMessageId = parsedMessageId;
        text = parsedText;
        return true;
    }
}
