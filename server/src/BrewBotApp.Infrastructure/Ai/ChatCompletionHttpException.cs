namespace BrewBotApp.Infrastructure.Ai;

/// <summary>Represents a sanitized failure during a Chat Completions HTTP attempt.</summary>
internal sealed class ChatCompletionHttpException : Exception
{
    public ChatCompletionHttpException(string message)
        : base(message) { }
}
