namespace BrewBotApp.Infrastructure.Ai;

/// <summary>Represents a sanitized failure while decoding a Chat Completions response.</summary>
internal sealed class ChatCompletionResponseException : Exception
{
    public ChatCompletionResponseException(string message)
        : base(message) { }
}
