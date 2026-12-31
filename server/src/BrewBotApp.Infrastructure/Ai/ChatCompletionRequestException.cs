namespace BrewBotApp.Infrastructure.Ai;

/// <summary>Represents a sanitized failure while building a Chat Completions request.</summary>
internal sealed class ChatCompletionRequestException : Exception
{
    public ChatCompletionRequestException(string message)
        : base(message) { }
}
