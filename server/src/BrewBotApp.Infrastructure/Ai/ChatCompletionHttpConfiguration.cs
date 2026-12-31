namespace BrewBotApp.Infrastructure.Ai;

/// <summary>Eager validation and fixed endpoint limits for Chat Completions HTTP calls.</summary>
internal static class ChatCompletionHttpConfiguration
{
    internal const int MaxApiKeyLength = 512;
    internal const int MaxModelLength = 128;
    internal const int MaxResponseBytes = 128 * 1024;
    internal const int MaxResponseHeadersLengthKb = 16;

    internal static readonly TimeSpan MaxTimeout = TimeSpan.FromSeconds(60);
    internal static readonly Uri EndpointUri = new(
        "https://api.openai.com/v1/chat/completions",
        UriKind.Absolute
    );

    internal static void Validate(
        string apiKey,
        string model,
        int maxCompletionTokens,
        TimeSpan timeout
    )
    {
        ChatCompletionHttpConfiguration.ValidateApiKey(apiKey, nameof(apiKey));
        ChatCompletionHttpConfiguration.ValidateModel(model, nameof(model));

        if (maxCompletionTokens <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(maxCompletionTokens),
                "MaxCompletionTokens must be positive."
            );
        }

        ChatCompletionHttpConfiguration.ValidateTimeout(timeout, nameof(timeout));
    }

    internal static void ValidateTimeout(TimeSpan timeout, string paramName)
    {
        if (timeout <= TimeSpan.Zero || timeout > ChatCompletionHttpConfiguration.MaxTimeout)
        {
            throw new ArgumentOutOfRangeException(
                paramName,
                "Timeout must be positive and at most 60 seconds."
            );
        }
    }

    private static void ValidateApiKey(string apiKey, string paramName)
    {
        if (
            string.IsNullOrEmpty(apiKey)
            || apiKey.Length > ChatCompletionHttpConfiguration.MaxApiKeyLength
        )
        {
            throw new ArgumentException("Invalid API key.", paramName);
        }

        // RFC 6750 / RFC 9110 token68: 1*( ALPHA / DIGIT / "-" / "." / "_" / "~" / "+" / "/" ) *"="
        var hasBodyChar = false;
        var sawPadding = false;
        for (var i = 0; i < apiKey.Length; i++)
        {
            var ch = apiKey[i];
            if (ch == '=')
            {
                if (!hasBodyChar)
                {
                    throw new ArgumentException("Invalid API key.", paramName);
                }

                sawPadding = true;
                continue;
            }

            if (sawPadding || !ChatCompletionHttpConfiguration.IsSafeBearerTokenChar(ch))
            {
                throw new ArgumentException("Invalid API key.", paramName);
            }

            hasBodyChar = true;
        }

        if (!hasBodyChar)
        {
            throw new ArgumentException("Invalid API key.", paramName);
        }
    }

    private static void ValidateModel(string model, string paramName)
    {
        if (
            string.IsNullOrEmpty(model)
            || model.Length > ChatCompletionHttpConfiguration.MaxModelLength
        )
        {
            throw new ArgumentException("Invalid model identifier.", paramName);
        }

        for (var i = 0; i < model.Length; i++)
        {
            var ch = model[i];
            if (!ChatCompletionHttpConfiguration.IsSafeModelChar(ch))
            {
                throw new ArgumentException("Invalid model identifier.", paramName);
            }
        }
    }

    private static bool IsSafeBearerTokenChar(char ch) =>
        char.IsAsciiLetterOrDigit(ch) || ch is '-' or '.' or '_' or '~' or '+' or '/';

    private static bool IsSafeModelChar(char ch) =>
        char.IsAsciiLetterOrDigit(ch) || ch is '.' or '_' or ':' or '-';
}
