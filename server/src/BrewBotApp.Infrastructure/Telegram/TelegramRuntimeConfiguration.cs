using System.Globalization;
using System.Text;
using BrewBotApp.Infrastructure.Repositories;

namespace BrewBotApp.Infrastructure.Telegram;

/// <summary>
/// Eager validation and bounded runtime constants for a single-bot Telegram host boundary.
/// </summary>
internal static class TelegramRuntimeConfiguration
{
    internal const int MaxWebhookSecretLength = 256;
    internal const int MaxWebhookBodyBytes = 1024 * 1024;
    internal const int ReadChunkBytes = 16 * 1024;
    internal const int DispatchBatchSize = 8;

    internal static readonly TimeSpan DispatchLeaseDuration = TimeSpan.FromMinutes(2);
    internal static readonly TimeSpan OutboundSendTimeout = TimeSpan.FromSeconds(10);

    internal static string DeriveBotKey(string botToken, string paramName)
    {
        TelegramPlainTextSender.ValidateBotToken(botToken, paramName);

        var colonIndex = botToken.IndexOf(':');
        var prefix = botToken.AsSpan(0, colonIndex);
        if (
            prefix.Length == 0
            || prefix[0] == '0'
            || !long.TryParse(
                prefix,
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out var botId
            )
            || botId <= 0L
        )
        {
            throw new ArgumentException("Invalid Telegram bot token.", paramName);
        }

        var botKey = $"telegram:{botId.ToString(CultureInfo.InvariantCulture)}";
        TelegramInboxLockedRow.ValidateBotKey(botKey, paramName);
        return botKey;
    }

    internal static byte[] ValidateAndEncodeWebhookSecret(string webhookSecret, string paramName)
    {
        if (
            string.IsNullOrEmpty(webhookSecret)
            || webhookSecret.Length > TelegramRuntimeConfiguration.MaxWebhookSecretLength
        )
        {
            throw new ArgumentException("Invalid Telegram webhook secret.", paramName);
        }

        for (var i = 0; i < webhookSecret.Length; i++)
        {
            if (!TelegramRuntimeConfiguration.IsWebhookSecretChar(webhookSecret[i]))
            {
                throw new ArgumentException("Invalid Telegram webhook secret.", paramName);
            }
        }

        return Encoding.ASCII.GetBytes(webhookSecret);
    }

    private static bool IsWebhookSecretChar(char ch) =>
        char.IsAsciiLetterOrDigit(ch) || ch == '_' || ch == '-';
}
