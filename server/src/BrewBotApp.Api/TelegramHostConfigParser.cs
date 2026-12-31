using System.Data.Common;
using System.Globalization;
using BrewBotApp.Infrastructure.Persistence;

namespace BrewBotApp.Api;

internal static class TelegramHostConfigParser
{
    internal const string EnabledEnvVar = "BREWBOT_TELEGRAM_ENABLED";
    internal const string BotTokenEnvVar = "BREWBOT_TELEGRAM_BOT_TOKEN";
    internal const string WebhookSecretEnvVar = "BREWBOT_TELEGRAM_WEBHOOK_SECRET";
    internal const string RuntimeConnectionStringEnvVar = "BREWBOT_RUNTIME_CONNECTION_STRING";
    internal const string PortEnvVar = "BREWBOT_TELEGRAM_PORT";
    internal const string AiEnabledEnvVar = "BREWBOT_TELEGRAM_AI_ENABLED";
    internal const string OpenAiApiKeyEnvVar = "BREWBOT_OPENAI_API_KEY";
    internal const string OpenAiModelEnvVar = "BREWBOT_OPENAI_MODEL";
    internal const string AiTurnTokensEnvVar = "BREWBOT_TELEGRAM_AI_TURN_TOKENS";
    internal const string AiDailyTokensEnvVar = "BREWBOT_TELEGRAM_AI_DAILY_TOKENS";
    internal const int DefaultPort = 5081;

    private const int maxWebhookSecretLength = 256;
    private const int minPort = 1;
    private const int maxPort = 65535;

    internal const string DisabledDiagnostic =
        "Telegram host is disabled. Set BREWBOT_TELEGRAM_ENABLED=true to enable.";
    internal const string InvalidBotTokenDiagnostic =
        "Invalid Telegram host configuration: missing or invalid BREWBOT_TELEGRAM_BOT_TOKEN.";
    internal const string InvalidWebhookSecretDiagnostic =
        "Invalid Telegram host configuration: missing or invalid BREWBOT_TELEGRAM_WEBHOOK_SECRET.";
    internal const string InvalidConnectionStringDiagnostic =
        "Invalid Telegram host configuration: missing or invalid BREWBOT_RUNTIME_CONNECTION_STRING.";
    internal const string InvalidPortDiagnostic =
        "Invalid Telegram host configuration: invalid BREWBOT_TELEGRAM_PORT.";
    internal const string InvalidAiEnabledDiagnostic =
        "Invalid Telegram host configuration: invalid BREWBOT_TELEGRAM_AI_ENABLED.";
    internal const string InvalidOpenAiApiKeyDiagnostic =
        "Invalid Telegram host configuration: missing or invalid BREWBOT_OPENAI_API_KEY.";
    internal const string InvalidOpenAiModelDiagnostic =
        "Invalid Telegram host configuration: missing or invalid BREWBOT_OPENAI_MODEL.";
    internal const string InvalidAiTurnTokensDiagnostic =
        "Invalid Telegram host configuration: missing or invalid BREWBOT_TELEGRAM_AI_TURN_TOKENS.";
    internal const string InvalidAiDailyTokensDiagnostic =
        "Invalid Telegram host configuration: missing or invalid BREWBOT_TELEGRAM_AI_DAILY_TOKENS.";
    internal const string StartupFailedDiagnostic = "Telegram host failed to start.";

    internal static TelegramHostConfigParseResult Parse(
        Func<string, string?> getEnvironmentVariable
    )
    {
        ArgumentNullException.ThrowIfNull(getEnvironmentVariable);

        var enabled = getEnvironmentVariable(TelegramHostConfigParser.EnabledEnvVar);
        if (!string.Equals(enabled, "true", StringComparison.Ordinal))
        {
            return TelegramHostConfigParser.Fail(TelegramHostConfigParser.DisabledDiagnostic);
        }

        var botToken = getEnvironmentVariable(TelegramHostConfigParser.BotTokenEnvVar);
        if (!TelegramHostConfigParser.IsValidBotToken(botToken))
        {
            return TelegramHostConfigParser.Fail(
                TelegramHostConfigParser.InvalidBotTokenDiagnostic
            );
        }

        var webhookSecret = getEnvironmentVariable(TelegramHostConfigParser.WebhookSecretEnvVar);
        if (!TelegramHostConfigParser.IsValidWebhookSecret(webhookSecret))
        {
            return TelegramHostConfigParser.Fail(
                TelegramHostConfigParser.InvalidWebhookSecretDiagnostic
            );
        }

        var connectionString = getEnvironmentVariable(
            TelegramHostConfigParser.RuntimeConnectionStringEnvVar
        );
        if (!TelegramHostConfigParser.IsValidConnectionStringSyntax(connectionString))
        {
            return TelegramHostConfigParser.Fail(
                TelegramHostConfigParser.InvalidConnectionStringDiagnostic
            );
        }

        var portRaw = getEnvironmentVariable(TelegramHostConfigParser.PortEnvVar);
        if (!TelegramHostConfigParser.TryParsePort(portRaw, out var port))
        {
            return TelegramHostConfigParser.Fail(TelegramHostConfigParser.InvalidPortDiagnostic);
        }

        var aiEnabled = getEnvironmentVariable(TelegramHostConfigParser.AiEnabledEnvVar);
        TelegramHostAiSettings? aiSettings = null;
        if (aiEnabled is not null && !string.Equals(aiEnabled, "false", StringComparison.Ordinal))
        {
            if (!string.Equals(aiEnabled, "true", StringComparison.Ordinal))
            {
                return TelegramHostConfigParser.Fail(
                    TelegramHostConfigParser.InvalidAiEnabledDiagnostic
                );
            }

            var apiKey = getEnvironmentVariable(TelegramHostConfigParser.OpenAiApiKeyEnvVar);
            if (string.IsNullOrWhiteSpace(apiKey))
            {
                return TelegramHostConfigParser.Fail(
                    TelegramHostConfigParser.InvalidOpenAiApiKeyDiagnostic
                );
            }

            var model = getEnvironmentVariable(TelegramHostConfigParser.OpenAiModelEnvVar);
            if (string.IsNullOrWhiteSpace(model))
            {
                return TelegramHostConfigParser.Fail(
                    TelegramHostConfigParser.InvalidOpenAiModelDiagnostic
                );
            }

            var turnTokensRaw = getEnvironmentVariable(TelegramHostConfigParser.AiTurnTokensEnvVar);
            if (
                !TelegramHostConfigParser.TryParsePositiveAsciiInt32(
                    turnTokensRaw,
                    out var turnTokens
                )
            )
            {
                return TelegramHostConfigParser.Fail(
                    TelegramHostConfigParser.InvalidAiTurnTokensDiagnostic
                );
            }

            var dailyTokensRaw = getEnvironmentVariable(
                TelegramHostConfigParser.AiDailyTokensEnvVar
            );
            if (
                !TelegramHostConfigParser.TryParsePositiveAsciiInt32(
                    dailyTokensRaw,
                    out var dailyTokens
                )
            )
            {
                return TelegramHostConfigParser.Fail(
                    TelegramHostConfigParser.InvalidAiDailyTokensDiagnostic
                );
            }

            aiSettings = new TelegramHostAiSettings(apiKey, model, turnTokens, dailyTokens);
        }

        var settings = new TelegramHostSettings(
            botToken!,
            webhookSecret!,
            connectionString!,
            port,
            aiSettings
        );
        return new TelegramHostConfigParseResult(true, settings, 0, null);
    }

    private static TelegramHostConfigParseResult Fail(string constantDiagnostic) =>
        new(false, null, 1, constantDiagnostic);

    private static bool IsValidBotToken(string? botToken)
    {
        if (string.IsNullOrEmpty(botToken))
        {
            return false;
        }

        var colonIndex = -1;
        for (var i = 0; i < botToken.Length; i++)
        {
            var ch = botToken[i];
            if (ch == ':')
            {
                if (colonIndex >= 0 || i == 0)
                {
                    return false;
                }

                colonIndex = i;
                continue;
            }

            if (colonIndex < 0)
            {
                if (!char.IsAsciiDigit(ch))
                {
                    return false;
                }
            }
            else if (!TelegramHostConfigParser.IsAsciiTokenOrSecretChar(ch))
            {
                return false;
            }
        }

        if (colonIndex <= 0 || colonIndex == botToken.Length - 1)
        {
            return false;
        }

        var prefix = botToken.AsSpan(0, colonIndex);
        return prefix[0] != '0'
            && long.TryParse(prefix, NumberStyles.None, CultureInfo.InvariantCulture, out var botId)
            && botId > 0L;
    }

    private static bool IsValidWebhookSecret(string? webhookSecret)
    {
        if (
            string.IsNullOrEmpty(webhookSecret)
            || webhookSecret.Length > TelegramHostConfigParser.maxWebhookSecretLength
        )
        {
            return false;
        }

        for (var i = 0; i < webhookSecret.Length; i++)
        {
            if (!TelegramHostConfigParser.IsAsciiTokenOrSecretChar(webhookSecret[i]))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsValidConnectionStringSyntax(string? connectionString)
    {
        if (
            string.IsNullOrWhiteSpace(connectionString)
            || !string.Equals(connectionString, connectionString.Trim(), StringComparison.Ordinal)
            || connectionString.Contains('\0', StringComparison.Ordinal)
            || connectionString.Contains('\r', StringComparison.Ordinal)
            || connectionString.Contains('\n', StringComparison.Ordinal)
        )
        {
            return false;
        }

        DbConnectionStringBuilder rawBuilder;
        try
        {
            rawBuilder = new DbConnectionStringBuilder { ConnectionString = connectionString };
        }
        catch (ArgumentException)
        {
            return false;
        }

        if (rawBuilder.TryGetValue("Port", out var portObj))
        {
            var portText = portObj?.ToString();
            if (!TelegramHostConfigParser.IsValidExplicitPortString(portText))
            {
                return false;
            }
        }

        return RuntimeConnectionStringValidator.IsValid(connectionString);
    }

    private static bool TryParsePort(string? rawPort, out int port)
    {
        if (rawPort is null)
        {
            port = TelegramHostConfigParser.DefaultPort;
            return true;
        }

        if (!TelegramHostConfigParser.IsValidExplicitPortString(rawPort))
        {
            port = 0;
            return false;
        }

        port = int.Parse(rawPort, NumberStyles.None, CultureInfo.InvariantCulture);
        return true;
    }

    private static bool IsValidExplicitPortString(string? value)
    {
        if (string.IsNullOrEmpty(value) || value[0] == '0')
        {
            return false;
        }

        for (var i = 0; i < value.Length; i++)
        {
            if (!char.IsAsciiDigit(value[i]))
            {
                return false;
            }
        }

        return int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed)
            && parsed >= TelegramHostConfigParser.minPort
            && parsed <= TelegramHostConfigParser.maxPort;
    }

    private static bool TryParsePositiveAsciiInt32(string? value, out int parsed)
    {
        parsed = 0;
        if (string.IsNullOrEmpty(value) || value[0] == '0')
        {
            return false;
        }

        for (var i = 0; i < value.Length; i++)
        {
            if (!char.IsAsciiDigit(value[i]))
            {
                return false;
            }
        }

        return int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out parsed)
            && parsed > 0;
    }

    private static bool IsAsciiTokenOrSecretChar(char ch) =>
        char.IsAsciiLetterOrDigit(ch) || ch == '_' || ch == '-';
}
